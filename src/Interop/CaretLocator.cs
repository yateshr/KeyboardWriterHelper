using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace KeyboardWriterHelper
{
    // ---- Where the text cursor is, in another program ----

    // The suggestion bar appears just above the word being typed. Windows does not give one answer
    // for "where is the cursor", so two ways are tried in turn:
    //   1. The classic caret (Notepad, WordPad, most older programs and many dialogs): instant.
    //   2. UI Automation, the accessibility interface (browsers, Word, Visual Studio Code, most
    //      modern programs): it can take a few milliseconds, so the answer is remembered for a
    //      moment, and a program that never answers is not asked again for a minute.
    // When neither knows, the caller uses the corner chosen in the settings.
    static class CaretLocator
    {
        [DllImport("user32.dll")]
        static extern bool LogicalToPhysicalPointForPerMonitorDPI(IntPtr hwnd, ref Native.POINT point);

        // Programs where Automation gave nothing, and until which tick count they are not asked again.
        // A browser only switches its accessibility on when first asked, so the first miss costs just a
        // few seconds; programs that keep failing are left alone for a minute.
        static readonly Dictionary<string, int> silentUntil = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, int> misses = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        static Rectangle? lastAnswer;
        static IntPtr lastWindow;
        static int lastAnswerAt;

        const int AnswerLivesMs = 800;
        const int AutomationBudgetMs = 250;
        const int FirstMissMs = 2500, KeepsMissingMs = 60000;

        // The text cursor as a thin rectangle in screen pixels, or null. how says which way found it.
        public static Rectangle? Find(IntPtr foreground, out string how)
        {
            how = null;
            if (foreground == IntPtr.Zero) return null;

            Rectangle? caret = FromCaret(foreground);
            if (caret.HasValue) { how = "caret"; return caret; }

            int now = Environment.TickCount;
            if (lastAnswer.HasValue && lastWindow == foreground && unchecked(now - lastAnswerAt) < AnswerLivesMs)
            {
                how = "accessibility (just asked)";
                return lastAnswer;
            }

            string app = Native.ProcessNameOf(foreground);
            int until;
            lock (silentUntil)
                if (silentUntil.TryGetValue(app, out until) && unchecked(until - now) > 0) return null;

            Rectangle? found = FromAutomation();
            if (found.HasValue)
            {
                lastAnswer = found;
                lastWindow = foreground;
                lastAnswerAt = Environment.TickCount;
                how = "accessibility";
                lock (silentUntil) misses.Remove(app);
                return found;
            }
            lock (silentUntil)
            {
                int count;
                misses.TryGetValue(app, out count);
                misses[app] = count + 1;
                silentUntil[app] = Environment.TickCount + (count == 0 ? FirstMissMs : KeepsMissingMs);
            }
            return null;
        }

        // Loads and compiles the accessibility code ahead of time (it takes a moment the first time),
        // on a thread of its own, so the first suggestion bar is not slow.
        public static void Warm()
        {
            Thread warm = new Thread(delegate()
            {
                try { AskAutomation(); }
                catch (Exception) { }
            });
            warm.IsBackground = true;
            warm.Start();
        }

        // The classic caret of the program in front: GetGUIThreadInfo.
        static Rectangle? FromCaret(IntPtr foreground)
        {
            try
            {
                uint thread = Native.GetWindowThreadProcessId(foreground, IntPtr.Zero);
                Native.GUITHREADINFO info = new Native.GUITHREADINFO();
                info.cbSize = Native.GuiThreadInfoSize;
                if (!Native.GetGUIThreadInfo(thread, ref info) || info.hwndCaret == IntPtr.Zero) return null;
                int height = info.rcCaret.Bottom - info.rcCaret.Top;
                if (height <= 0) return null;
                Native.POINT top = new Native.POINT { X = info.rcCaret.Left, Y = info.rcCaret.Top };
                if (!Native.ClientToScreen(info.hwndCaret, ref top)) return null;
                // A program that does not scale itself for this screen reports its own pixels.
                try { LogicalToPhysicalPointForPerMonitorDPI(info.hwndCaret, ref top); }
                catch (EntryPointNotFoundException) { }
                return new Rectangle(top.X, top.Y, Math.Max(1, info.rcCaret.Right - info.rcCaret.Left), height);
            }
            catch (Exception) { return null; }
        }

        // UI Automation, on a thread of its own with a time limit: a program that does not answer
        // must never hold up the bar.
        static Rectangle? FromAutomation()
        {
            Rectangle? result = null;
            Thread worker = new Thread(delegate()
            {
                try { result = AskAutomation(); }
                catch (Exception) { }
            });
            worker.IsBackground = true;
            worker.Start();
            if (!worker.Join(AutomationBudgetMs)) return null;
            return result;
        }

        static Rectangle? AskAutomation()
        {
            AutomationElement element = AutomationElement.FocusedElement;
            if (element == null) return null;

            object pattern;
            if (element.TryGetCurrentPattern(TextPattern.Pattern, out pattern))
            {
                TextPatternRange[] selection = ((TextPattern)pattern).GetSelection();
                if (selection != null && selection.Length > 0)
                {
                    TextPatternRange range = selection[0];
                    // The cursor sits at the start of the selection. A cursor without a selection has
                    // no size, so the character after it (or the one before) is measured instead.
                    System.Windows.Rect[] rects = range.GetBoundingRectangles();
                    if (rects.Length > 0 && rects[0].Height > 0)
                        return new Rectangle((int)rects[0].Left, (int)rects[0].Top, 1, (int)rects[0].Height);

                    TextPatternRange after = range.Clone();
                    after.MoveEndpointByUnit(TextPatternRangeEndpoint.End, TextUnit.Character, 1);
                    rects = after.GetBoundingRectangles();
                    if (rects.Length > 0 && rects[0].Height > 0)
                        return new Rectangle((int)rects[0].Left, (int)rects[0].Top, 1, (int)rects[0].Height);

                    TextPatternRange before = range.Clone();
                    before.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -1);
                    rects = before.GetBoundingRectangles();
                    if (rects.Length > 0 && rects[rects.Length - 1].Height > 0)
                    {
                        System.Windows.Rect last = rects[rects.Length - 1];
                        return new Rectangle((int)last.Right, (int)last.Top, 1, (int)last.Height);
                    }
                }
            }

            // No cursor to ask about: put the bar by the field itself, above its first line.
            System.Windows.Rect field = element.Current.BoundingRectangle;
            if (field.IsEmpty || field.Width <= 0 || field.Height <= 0) return null;
            int lineHeight = (int)Math.Min(field.Height, 24);
            return new Rectangle((int)field.Left + 8, (int)field.Top, 1, lineHeight);
        }
    }
}
