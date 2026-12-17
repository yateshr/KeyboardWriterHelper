# Changelog

Newest first. Versions 1.1 to 1.10, then 2.1, 2.2... (see `version.txt`).

## 2.3

Where the suggestion bar shows, and typing over a remote connection:

- **The suggestion bar now appears by the text cursor**, just above the line you are typing, instead of in a
  screen corner. It finds the cursor in Notepad, Word and most classic programs directly, and in browsers and
  modern programs through Windows accessibility. Where a program does not say where its cursor is, it uses the
  bottom left. Pick a fixed corner instead in Settings > Corrections. Everyone who still had the old default
  (bottom left) is moved to "by the text cursor" once.
- **Controlling another PC (Remote Desktop, AnyDesk, TeamViewer, Chrome Remote Desktop...)** no longer confuses
  the app when both PCs have it:
  - the PC in front of you stays out of the remote window, so words are not corrected twice;
  - the PC being controlled now counts keys that a remote-control program types as typing. Before, it ignored
    them, because it ignores everything that another program types, so nothing was corrected on that PC.
  Both are switches in Settings > Corrections, and Diagnostics says plainly when keys are arriving from another
  program. The built-in lists are `data\remote-clients.txt`, `remote-hosts.txt` and `remote-titles.txt`.
- The end-to-end test also types the way a remote-control program does, with the setting on and off.

Accuracy for the words you type wrong:

- **its / it's, your / you're, their / they're, lets / let's.** Fixed where the words prove it:
  `its been`, `its not`, `its very good`, `its fine to`, `its fine.`, `I think its ok`, `your not`, `your right about`,
  `their going to`, `lets go`. Where a noun could follow (`its fine china`, `its true value`, `its about page`,
  `your doing`, `she lets go`) it stays as typed. Typed in capitals, the fix stays in capitals (`ITS NOT OK` -> `IT'S NOT OK`).
- **A key that bounced in the middle of a word** is fixed: `acccident`, `asssume`, `wallls`, `sorrry`. Words stretched on
  purpose (`sooo`, `yesss`, `heyyy`, `hmmm`) are still left alone.
- **Words typed without a vowel**: `wht` -> `what`, `hgh` -> `high`, `npt` -> `not`. A switch in Settings >
  Corrections turns it off; common abbreviations (`pls`, `msg`, `ppl`, `gps`, `css`, `npm` and about 100 more) and the
  ones in the test lists are never touched, and it is off in "Careful programs".
- `te` becomes `the`.
- Measured: on the project's own misspelling list 96.8% -> 97.3% right; on a realistic benchmark of 4,000 slips of
  common words 71.5% -> 73.6% (11% of those slips turn into another real word, which no spell checker can fix).
  595 -> 611 typing and must-not-change tests.

## 2.2

- **New look.** The settings window is redesigned: a side menu (General, Corrections,
  My words, My fixes, Programs, Typos, Learning, Statistics, About), cards with on/off
  switches and a short explanation under each setting, big-number statistics, and
  proper type (Segoe UI and Semibold in a fixed scale that follows Windows display scaling).
- Light and dark, following the Windows app setting, including the title bar, scrollbars,
  lists, drop-downs and the tray menu. The window can be resized.
- **The suggestion bar now appears in the bottom-left corner** of the screen (it was top-right).
- The suggestion bar and every message (update available, update
  problems, confirmations) use the same colours and type, instead of the grey Windows boxes.
- **New logo**: a green keycap with an A and a check badge, drawn from shapes so it is sharp at every size.
  Used for the app icon, the tray icon (green, grey or amber), the settings window and the installer.
- **Settings > Diagnostics**: whether the app is seeing your keys, which programs were skipped and why,
  where it runs (including "runs as administrator"), and a **Copy report** button for bug reports. It holds
  numbers and program names only. Errors the app caught are also written to an error log you can open there.
- **Careful programs** (Settings > Programs): in the programs you list, only clear spelling mistakes are fixed,
  when you press Space: no grammar or phrase changes, no capitals, no symbols, no suggestion bar.
- **Where the suggestion bar appears** is a setting: bottom left (the new default), bottom right, top left or top right.
- **Back up**: save My words, My fixes and your program lists to one text file, and load them on another PC.
- A short **welcome** the first time it runs, instead of a balloon that disappears.
- More Hindi words typed in English letters are left alone.
- The settings window has an automatic **layout test** (every page at three window sizes). It found and fixed
  buttons running past the edge, a sideways scrollbar, and a side menu that did not fit a small window.
- **Licence**: PolyForm Noncommercial 1.0.0. Free for personal and non-commercial use with credit and a link to
  the repository; no commercial use. Contributing guide, issue templates and a release checklist are new too.
- Packaging for **winget** and **Scoop** can be generated from a release (`packaging\make-manifests.ps1`), and the
  release workflow signs the exe and the installer when a certificate is added as a repository secret.
- About shows who made the app.
- **Installer.** There are now two downloads: the portable exe as before, and a setup
  (`KeyboardWriterHelper-Setup-<version>.exe`) with a welcome picture, a "before you install"
  page, what is new, credits and "made by", a "you are all set" page, and a joke at the end.
  It installs for your account only (no administrator), adds a Start menu entry, optionally starts
  with Windows, and uninstalls cleanly from Windows Settings, asking whether to keep your settings.
  The built-in updater keeps working on an installed copy.
- Fully usable from the keyboard (Tab, arrow keys in the side menu, Space on switches).
- New About page: version, update check, privacy and credits.
- Fixed `resrat` becoming `resort` instead of `restart`.

## 2.1

- **Automatic updates.** Half a minute after start, and then once a day, the app looks at the
  latest GitHub release. If there is no newer version it says nothing. If there is one, a
  tray notice appears; click it (or "Update to ..." in the tray menu) and the app downloads
  the new exe, checks its SHA-256 against the release's `SHA256SUMS.txt`, replaces itself
  and restarts. A download that does not match is thrown away.
- Tray menu: "Check for updates". Settings: turn the checks off.

## 1.10

- The tray icon now uses the new logo (rounded square, "Aa" and a check mark), in green when
  correcting, grey when paused and amber when the program in front is skipped.

## 1.9

- **Keyboard hook watchdog.** Windows can silently drop a keyboard hook, after which
  the app never sees another key and corrects nothing. If you have been typing or
  clicking but no key has reached the app for a few seconds, the hook is installed
  again. `stats.txt` shows how often this happened.
- New app icon and logo (`assets/`), also built into the exe.

## 1.8

- `stats.txt` now lists which programs' keys were ignored and why (excluded program,
  administrator window, full-screen window, password box), as counters only.
- Word, Excel, Outlook, browsers and other writing programs are no longer mistaken
  for full-screen games (Focus mode, F11).

## 1.7

- Built-in fixes from open misspelling data: Wikipedia lists of common misspellings,
  the Birkbeck corpus, Peter Norvig's data, LibreOffice AutoCorrect and the GitHub
  Typo Corpus. About 3,200 pairs, each checked against Windows' own spell checker and
  the app's tests. Credit and licences: `THIRD_PARTY_NOTICES.md`.
- `tools/build_open_fixes.py` rebuilds that list.

## 1.6

- More built-in fixes (hundreds of common misspellings), Windows phrases
  (`windows defender`) and more verbs for subject-verb agreement (`it behave`).
- Words that are not in the frequency list rank lower, so `dehaves` becomes `behaves`.
- `its` becomes `it's` in more places (`its not`, `its a`, `its been`).
- `theres`, `whats`, `youre` and similar contractions are fixed.

## 1.5 and earlier

- The correction popup is shown in the top right corner of the screen being typed on.
- The popup scales with Windows display scaling per monitor and grows on very large
  screens, so it is the same size to the eye everywhere.
- See the GitHub releases for versions 1.1 to 1.5.
