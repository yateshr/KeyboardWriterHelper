using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace KeyboardWriterHelper
{
    // What the speller says about one word.
    sealed class Suggestion
    {
        // The dictionary accepts the word as typed.
        public bool Known;
        // The replacement, or null to leave the word alone.
        public string Fix;
        // Further candidates, best first, for "next suggestion".
        public string[] Others = new string[0];
    }

    // The spelling choices of the settings window.
    sealed class SpellOptions
    {
        // The English spelling that supplies the suggestions ("" = the first one installed).
        public string MainLanguage = "";
        // Other English spellings are correct too ("colour" and "color").
        public bool AcceptVariants = true;
        // Let the word before help choose between candidates.
        public bool UseContext = true;
        public string KeyboardLayout = "Auto";
    }

    // Dictionary + ranking. Create and use on one thread.
    sealed class Speller : IDisposable
    {
        public readonly WindowsDictionary Dictionary;
        public readonly Ranker Ranker;

        public Speller() : this(new SpellOptions(), null) { }

        // ranker: the one of an earlier Speller, to save loading the lists again.
        public Speller(SpellOptions options, Ranker ranker)
        {
            Dictionary = new WindowsDictionary(options.MainLanguage, options.AcceptVariants);
            Ranker = ranker ?? new Ranker();
            Ranker.AcceptVariants = options.AcceptVariants;
            Ranker.UseContext = options.UseContext;
            Ranker.SetLayout(Ranker.ParseLayout(options.KeyboardLayout));
        }

        public void Dispose()
        {
            if (Dictionary != null) Dictionary.Dispose();
        }

        // previous: the word typed just before, lower case, or null.
        // cautious: see Ranker.Best.
        public Suggestion Check(string word, string previous, bool cautious)
        {
            return Check(word, previous == null ? null : new string[] { previous }, cautious);
        }

        public Suggestion Check(string word, string secondPrevious, string previous, bool cautious)
        {
            if (previous == null) return Check(word, (string[])null, cautious);
            return Check(word, secondPrevious == null ? new string[] { previous } : new string[] { secondPrevious, previous }, cautious);
        }

        public Suggestion Check(string word, string[] context, bool cautious)
        {
            Suggestion result = new Suggestion();
            bool certain;
            List<string> windows = Dictionary.Candidates(word, out certain);
            if (windows == null)
            {
                result.Known = true;
                return result;
            }
            List<string> others = new List<string>();
            string best = Ranker.Best(word, context, windows, certain, cautious, Dictionary.IsCorrect, null, others);
            if (best != null && best != word)
            {
                result.Fix = best;
                result.Others = others.ToArray();
            }
            return result;
        }

        public string PredictNext(string previous, string prefix)
        {
            return Ranker.PredictNext(previous, prefix);
        }

        public string PredictNext(string secondPrevious, string previous, string prefix)
        {
            return Ranker.PredictNext(secondPrevious, previous, prefix);
        }
    }

    // Counts only - never the text that was typed.
    sealed class Counters
    {
        public int Keys, Words, Corrections, Undone, TooSlow, Errors, SlowestKeyMs, HookReinstalls;
        // Keys another program typed (a remote-control tool, a text expander): not counted as typing.
        public int IgnoredFromPrograms;
        public string LastError;
        // Keys the app ignored, by program and reason ("WINWORD.EXE: full-screen
        // window"). Names of programs and numbers only, never typed text.
        readonly Dictionary<string, int> skipped = new Dictionary<string, int>();

        public void Skip(string app, string reason)
        {
            string key = (string.IsNullOrEmpty(app) ? "(unknown)" : app) + ": " + reason;
            lock (skipped)
            {
                int n;
                skipped.TryGetValue(key, out n);
                if (n > 0 || skipped.Count < 50) skipped[key] = n + 1;
            }
        }

        public string[] SkippedLines()
        {
            lock (skipped)
            {
                List<string> lines = new List<string>();
                foreach (KeyValuePair<string, int> pair in skipped) lines.Add(pair.Key + " = " + pair.Value);
                lines.Sort(StringComparer.Ordinal);
                return lines.ToArray();
            }
        }

        public void Error(Exception ex)
        {
            Errors++;
            LastError = ex.GetType().Name + ": " + ex.Message.Trim();
            ErrorLog.Write(ex);
        }
    }

    // Runs the Speller on its own thread and remembers the answers.
    sealed class SpellService : IDisposable
    {
        sealed class Request
        {
            public string Word;
            public string[] Context;
            public bool Cautious;
            // Asked ahead of time while the word is typed; nobody waits for it.
            // Sequence tells the worker whether a newer one has replaced it.
            public bool Prefetch;
            public int Sequence;
            public Suggestion Result;
            // Set instead of Word: switch to these spelling choices.
            public SpellOptions Options;
            // Waited on with a timeout and never disposed: a slim event only holds
            // a kernel handle when asked for one, and the worker may set it after
            // the keyboard thread has stopped waiting.
            public readonly ManualResetEventSlim Done = new ManualResetEventSlim(false);
            // Cautious and normal lookups of one word can differ.
            public string WordKey { get { return (Cautious ? "?" : "") + Word; } }
            public string Key { get { return Context == null || Context.Length == 0 ? WordKey : WordKey + "\u001f" + string.Join("\u001f", Context); } }
        }

        // Answers kept per generation: when the current one is full it becomes the
        // older one, so words in use stay cached instead of all being dropped at once.
        const int CacheGeneration = 2500;

        readonly BlockingCollection<Request> queue = new BlockingCollection<Request>();
        // The newest prefetch; older ones still in the queue are skipped.
        int latestPrefetch;
        readonly object cacheGate = new object();
        Dictionary<string, Suggestion> cache = new Dictionary<string, Suggestion>(StringComparer.Ordinal);
        Dictionary<string, Suggestion> olderCache = new Dictionary<string, Suggestion>(StringComparer.Ordinal);
        readonly ManualResetEvent ready = new ManualResetEvent(false);
        readonly Counters counters;
        readonly Thread worker;
        Exception startupError;
        volatile bool useContext;
        volatile Speller speller;

        // The dictionaries in use, and every English one Windows has.
        public string Languages { get; private set; }
        public string[] Installed { get; private set; }

        public SpellService(Counters counters, SpellOptions options)
        {
            this.counters = counters;
            useContext = options.UseContext;
            worker = new Thread(delegate() { Work(options); });
            worker.Name = "Spelling";
            worker.IsBackground = true;
            worker.SetApartmentState(ApartmentState.MTA);
            worker.Start();
            ready.WaitOne();
            if (startupError != null) throw new InvalidOperationException(startupError.Message, startupError);
        }

        void Work(SpellOptions options)
        {
            speller = null;
            try
            {
                speller = new Speller(options, null);
                Languages = speller.Dictionary.Languages;
                Installed = speller.Dictionary.Installed;
                // The first lookup loads the dictionary; pay for that now, not on a keystroke.
                speller.Check("speling", (string)null, false);
            }
            catch (Exception ex) { startupError = ex; }
            finally { ready.Set(); }
            if (startupError != null) return;

            foreach (Request request in queue.GetConsumingEnumerable())
            {
                if (request.Options != null)
                {
                    try
                    {
                        Speller oldSpeller = speller;
                        speller = new Speller(request.Options, oldSpeller != null ? oldSpeller.Ranker : null);
                        if (oldSpeller != null) oldSpeller.Dispose();
                        Languages = speller.Dictionary.Languages;
                        speller.Check("speling", (string)null, false);
                    }
                    catch (Exception ex) { counters.Error(ex); }
                    lock (cacheGate)
                    {
                        cache.Clear();
                        olderCache.Clear();
                    }
                    request.Done.Set();
                    continue;
                }

                // A prefetch overtaken by a newer one (the word grew) is not worth
                // the time; a lookup someone asked for may already be answered.
                if (request.Prefetch && request.Sequence != Thread.VolatileRead(ref latestPrefetch)) continue;
                Suggestion result = null;
                lock (cacheGate)
                    if (Recall(request.Key, out result) && !request.Prefetch)
                    {
                        request.Result = result;
                        request.Done.Set();
                        continue;
                    }
                if (result != null) continue;
                try { result = speller.Check(request.Word, request.Context, request.Cautious); }
                catch (Exception ex) { counters.Error(ex); }
                if (result != null)
                {
                    Remember(request.Key, result);
                    if (result.Known) Remember(request.WordKey, result);
                }
                request.Result = result;
                request.Done.Set();
            }

            // The COM objects are released on the thread that made them, once no
            // lookup can be running any more.
            Speller last = speller;
            speller = null;
            if (last != null) last.Dispose();
        }

        void Remember(string key, Suggestion result)
        {
            lock (cacheGate)
            {
                if (cache.Count >= CacheGeneration)
                {
                    olderCache = cache;
                    cache = new Dictionary<string, Suggestion>(StringComparer.Ordinal);
                }
                cache[key] = result;
            }
        }

        // Call with cacheGate held. An answer from the older generation moves up.
        bool Recall(string key, out Suggestion result)
        {
            if (cache.TryGetValue(key, out result)) return true;
            if (!olderCache.TryGetValue(key, out result)) return false;
            olderCache.Remove(key);
            cache[key] = result;
            return true;
        }

        // Switches to other spelling choices; returns once they are in effect.
        public void Configure(SpellOptions options)
        {
            useContext = options.UseContext;
            Request request = new Request { Options = options };
            queue.Add(request);
            request.Done.Wait(5000);
        }

        // Call from a non-STA thread. If the answer is not ready within budgetMs the
        // word is left alone this time (tooSlow, null) and the answer is cached for the next.
        public Suggestion Suggest(string word, string previous, bool cautious, int budgetMs, out bool tooSlow)
        {
            return Suggest(word, previous == null ? null : new string[] { previous }, cautious, budgetMs, out tooSlow);
        }

        public Suggestion Suggest(string word, string secondPrevious, string previous, bool cautious, int budgetMs, out bool tooSlow)
        {
            string[] context = previous == null ? null : secondPrevious == null ? new string[] { previous } : new string[] { secondPrevious, previous };
            return Suggest(word, context, cautious, budgetMs, out tooSlow);
        }

        public Suggestion Suggest(string word, string[] context, bool cautious, int budgetMs, out bool tooSlow)
        {
            tooSlow = false;
            string[] usedContext = useContext ? context : null;
            Suggestion cached;
            if (Cached(word, usedContext, cautious, out cached)) return cached;

            Request request = new Request { Word = word, Context = usedContext, Cautious = cautious };
            try { queue.Add(request); }
            catch (InvalidOperationException) { return null; } // shutting down
            if (request.Done.Wait(budgetMs)) return request.Result;
            tooSlow = true;
            return null;
        }

        // Starts the lookup Suggest will make for this word, without waiting.
        // Called on every letter, so the answer is usually ready by the Space.
        public void Prefetch(string word, string[] context, bool cautious)
        {
            string[] usedContext = useContext ? context : null;
            Suggestion cached;
            if (Cached(word, usedContext, cautious, out cached)) return;
            Request request = new Request { Word = word, Context = usedContext, Cautious = cautious, Prefetch = true,
                                            Sequence = Interlocked.Increment(ref latestPrefetch) };
            try { queue.Add(request); }
            catch (InvalidOperationException) { } // shutting down
        }

        bool Cached(string word, string[] usedContext, bool cautious, out Suggestion cached)
        {
            string wordKey = (cautious ? "?" : "") + word;
            string key = usedContext == null || usedContext.Length == 0 ? wordKey : wordKey + "\u001f" + string.Join("\u001f", usedContext);
            lock (cacheGate)
            {
                if (Recall(wordKey, out cached) && (cached.Known || !useContext || usedContext == null || usedContext.Length == 0)) return true;
                return Recall(key, out cached);
            }
        }

        public string PredictNext(string previous, string prefix)
        {
            Speller s = speller;
            return s != null && s.Ranker != null ? s.Ranker.PredictNext(previous, prefix) : null;
        }

        public string PredictNext(string secondPrevious, string previous, string prefix)
        {
            Speller s = speller;
            return s != null && s.Ranker != null ? s.Ranker.PredictNext(secondPrevious, previous, prefix) : null;
        }

        // rows: the letters of the keyboard layout in use (Native.LetterRows).
        public void UpdateLayout(string[] rows)
        {
            Speller s = speller;
            if (s != null && s.Ranker != null) s.Ranker.UpdateActiveLayout(rows);
        }

        // Lets the worker finish the lookup in hand; it then releases the dictionaries.
        public void Dispose()
        {
            try { queue.CompleteAdding(); }
            catch (ObjectDisposedException) { }
            worker.Join(2000);
        }
    }
}
