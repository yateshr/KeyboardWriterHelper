using System;
using System.Collections.Generic;

namespace KeyboardWriterHelper
{
    // Words that sound the same as a contraction but are another word: its / it's,
    // your / you're, their / they're, lets / let's. They cannot go in the phrase table
    // because "its fine china" and "your right hand" are correct as they stand.
    //
    // The rule, in order of how sure it can be:
    //   1. The next word cannot follow the possessive at all ("its been", "your not",
    //      "their going"): fix it at once.
    //   2. The next word is an adjective that may be either ("its fine", "your right"):
    //      fix it only with proof - the sentence ends there, a clause word came before
    //      ("I think its fine"), or the word after it (to, that, because...) shows it is a
    //      statement about something. For that third word the fix reaches back two words.
    //   3. An intensifier ("its very", "its really") needs the word after it to be one of
    //      those adjectives: "its very good" but not "its very existence".
    // Anything else is left alone: changing correct text is worse than missing a mistake.
    static class ContractionRules
    {
        sealed class Pair
        {
            public string Contraction;
            // Words that cannot follow the possessive.
            public HashSet<string> Strong;
            // Adjectives that can follow either, and what proves the contraction.
            public HashSet<string> Adjectives;
            public HashSet<string> Connectors;
        }

        static HashSet<string> Words(string list)
        {
            return new HashSet<string>(list.Split(new char[] { ' ', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
        }

        // Words that cannot begin a noun after "its": articles, pronouns, adverbs, the
        // -ing forms of be/go/get, prepositions and conjunctions. A hyphenated compound
        // ("its in-house team") never gets here: the engine does not treat it as prose.
        static readonly string CommonStrong =
            "a an the this these those some any no every each all both my your our their his her another such " +
            "what how why when where whether if because although though while since until unless than that " +
            "been got gotten " +
            "not never always just still also really very so too quite almost already now then " +
            "probably definitely actually basically simply certainly surely perhaps maybe usually " +
            "often sometimes rarely nearly rather much " +
            "me him them us you i we they he she it there here " +
            "in on at for with like from to by as into onto upon within without behind beside near " +
            "around across against along through during between before after over under up down out off";

        static readonly Pair Its = new Pair
        {
            Contraction = "it's",
            Strong = Words(CommonStrong.Replace("very ", "")),
            Adjectives = Words(
                "important true easy hard fine possible impossible okay ok good bad great nice clear obvious " +
                "necessary essential interesting difficult simple late early free safe normal wrong right " +
                "correct enough worth ready done funny strange weird sad cold hot warm cool sure tough crazy " +
                "amazing awesome beautiful perfect sunny rainy windy cloudy foggy quiet dark open available " +
                "broken empty full big small heavy expensive cheap quick slow fast useful helpful worthwhile " +
                "likely unlikely unclear unfair fair legal illegal complicated annoying frustrating exciting " +
                "going coming getting raining snowing becoming"),
            Connectors = Words("to that for when if because enough with about but so as than since until again now " +
                               "home back out away better worse")
        };

        static readonly Pair Your = new Pair
        {
            Contraction = "you're",
            Strong = Words(
                "a an the not never always just still also really so too quite gonna"),
            Adjectives = Words(
                "right wrong correct great good nice awesome amazing funny crazy late early ready sure safe fine " +
                "okay ok smart brilliant perfect beautiful lucky special welcome"),
            Connectors = Words("that because if when but so as than enough about again now here there")
        };

        static readonly Pair Their = new Pair
        {
            Contraction = "they're",
            Strong = Words(
                "a an the not never always just still also really so too quite gonna"),
            Adjectives = Words(
                "right wrong correct late early ready sure safe fine okay ok great good nice awesome amazing funny crazy"),
            Connectors = Words("that because if when but so as than enough about again now here there")
        };

        // Intensifiers: "its very good", not "its very existence".
        static readonly HashSet<string> Intensifiers = Words("very extremely incredibly fairly pretty");

        // Words before a possessive-or-contraction that start a statement.
        static readonly HashSet<string> Introducers = Words(
            "think thought know knew believe say said says hope guess feel felt mean means because when if that but " +
            "and so since while although though whether where as then what seems seem looks look sounds sound how why " +
            "now maybe perhaps probably obviously clearly apparently actually thank thanks yes no oh well hey ok okay");

        // Adjectives a clause word before "its" is enough proof for ("I think its ok"): the others can
        // just as well start a noun phrase ("we know its true value", "its good name").
        static readonly HashSet<string> IntroducerAdjectives = Words("ok okay worth enough");

        // lets / let's: "let's go", but "she lets go" and "this lets us".
        static readonly HashSet<string> LetsVerbs = Words(
            "go see do get try make start begin say talk hope just be keep stop take look find meet eat play work move " +
            "leave check forget face fix call ask wait pray celebrate party hang grab head roll dance cut give hear " +
            "imagine pretend remember review run share skip stay switch think use watch write discuss finish continue " +
            "focus figure clarify agree build create hurry");
        static readonly HashSet<string> LetsIntroducers = Words(
            "and but so okay ok well now then hey yes no please oh ah right alright anyway first next finally why");

        static Pair PairFor(string word)
        {
            if (string.Equals(word, "its", StringComparison.OrdinalIgnoreCase)) return Its;
            if (string.Equals(word, "your", StringComparison.OrdinalIgnoreCase)) return Your;
            if (string.Equals(word, "their", StringComparison.OrdinalIgnoreCase)) return Their;
            return null;
        }

        static bool AllCapitals(string word)
        {
            return word.Length > 1 && word == word.ToUpperInvariant();
        }

        static bool Plain(string word)
        {
            foreach (char c in word) if (!char.IsLetter(c)) return false;
            return word.Length > 0;
        }

        static bool EndsSentence(string terminator)
        {
            return !string.IsNullOrEmpty(terminator) && ".,;:!?".IndexOf(terminator[0]) >= 0;
        }

        // context = the words of the sentence so far, oldest first, without `current`.
        // Returns the replacement for lead + current, or null.
        public static string Correct(string[] context, string current, string terminator, out string lead)
        {
            lead = null;
            if (context == null || context.Length == 0 || string.IsNullOrEmpty(current) || !Plain(current)) return null;
            if (AllCapitals(current)) return null;
            int last = context.Length - 1;
            string previous = context[last];

            // lets go -> let's go
            if (string.Equals(previous, "lets", StringComparison.OrdinalIgnoreCase) && !AllCapitals(previous) && LetsVerbs.Contains(current))
            {
                bool startsSentence = context.Length == 1 || LetsIntroducers.Contains(context[last - 1]);
                if (startsSentence)
                {
                    lead = previous + " ";
                    return "let's " + current;
                }
                return null;
            }

            // its / your / their followed by the word just typed
            Pair pair = PairFor(previous);
            if (pair != null && !AllCapitals(previous))
            {
                if (pair.Strong.Contains(current))
                {
                    lead = previous + " ";
                    return pair.Contraction + " " + current;
                }
                if (pair.Adjectives.Contains(current))
                {
                    bool proven = EndsSentence(terminator) ||
                                  (context.Length > 1 && Introducers.Contains(context[last - 1]) && IntroducerAdjectives.Contains(current));
                    if (proven)
                    {
                        lead = previous + " ";
                        return pair.Contraction + " " + current;
                    }
                }
                return null;
            }

            // its fine to -> it's fine to; its very good -> it's very good
            if (context.Length >= 2)
            {
                string possessive = context[last - 1];
                Pair outer = PairFor(possessive);
                if (outer != null && !AllCapitals(possessive))
                {
                    bool adjective = outer.Adjectives.Contains(previous) && outer.Connectors.Contains(current);
                    bool intensified = Intensifiers.Contains(previous) && outer.Adjectives.Contains(current);
                    if (adjective || intensified)
                    {
                        lead = possessive + " " + previous + " ";
                        return outer.Contraction + " " + previous + " " + current;
                    }
                }
            }
            return null;
        }
    }
}
