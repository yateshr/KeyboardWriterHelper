using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Forms;

namespace KeyboardWriterHelper
{
    // ---- Remote control: typing on one PC that happens on another ----

    // When you control another PC (Remote Desktop, AnyDesk, TeamViewer...), your keys are
    // typed twice over: once on the PC in front of you, then on the other one. Both can have
    // this app. The rules are:
    //   - The PC in front of you stays out of the remote window (the other PC corrects the
    //     words where they really land).
    //   - The PC being controlled counts keys that a remote-control program types as typing.
    //     The app normally ignores keys that another program types, because they are not the
    //     user's spelling; this is the one exception.
    // The lists are in data\remote-clients.txt, remote-hosts.txt and remote-titles.txt.
    static class RemoteControl
    {
        static readonly HashSet<string> Clients = Data.Words("remote-clients.txt");
        static readonly HashSet<string> Hosts = Data.Words("remote-hosts.txt");
        static readonly List<string> Titles = Data.Lines("remote-titles.txt");

        // The program in front is one you control another PC with.
        public static bool IsClientProgram(string exe)
        {
            return !string.IsNullOrEmpty(exe) && Clients.Contains(exe);
        }

        // A window title that shows a remote screen ("... - Chrome Remote Desktop").
        public static bool IsRemoteTitle(string title)
        {
            if (string.IsNullOrEmpty(title)) return false;
            foreach (string part in Titles)
                if (title.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        // The name of a program running on this PC that lets someone type here from another PC, or null.
        public static string RunningHost()
        {
            Process[] all;
            try { all = Process.GetProcesses(); }
            catch (Exception) { return null; }
            string found = null;
            foreach (Process p in all)
            {
                try { if (found == null && Hosts.Contains(p.ProcessName)) found = p.ProcessName; }
                catch (Exception) { }
                finally { p.Dispose(); }
            }
            return found;
        }

        // This program runs inside a Remote Desktop session.
        public static bool InRemoteSession
        {
            get { return SystemInformation.TerminalServerSession; }
        }
    }
}
