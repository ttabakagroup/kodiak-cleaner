import { icons } from "../icons.mjs";
import { pageHead } from "../layout.mjs";
import { cliCommands, cliSetUp, cliTools, cliOpen, exitCodes, cliExamples, cliRunOptions, cliRunSample, cliPages, cliSettingsPages, cliInternal, msiOptions, linuxCommands, cleanItems, cmd, pre } from "../cli.mjs";

// Command Line (Ted, 2026-11-28): every command-line argument in one easy-to-find place, linked from the footer, the FAQ,
// the Features page's Command Line section and the Download page. The lists live in src/cli.mjs.
export default function commandLine() {
  const table = (label, rows, head = "Command") => `<div class="table-wrap reveal" tabindex="0" role="region" aria-label="${label}"><table class="cli"><thead><tr><th scope="col">${head}</th><th scope="col">What It Does</th></tr></thead><tbody>
      ${rows.map(([c, d]) => `<tr><td>${cmd(c)}</td><td>${d}</td></tr>`).join("")}
    </tbody></table></div>`;
  const keys = (label, rows) => `<div class="table-wrap reveal" tabindex="0" role="region" aria-label="${label}"><table class="cli"><thead><tr><th scope="col">Key</th><th scope="col">Opens</th></tr></thead><tbody>
      ${rows.map(([k, t]) => `<tr><td><code>--page=${k}</code></td><td>${t}</td></tr>`).join("")}
    </tbody></table></div>`;

  const body = `
${pageHead("Command Line", "Every command-line argument Kodiak Cleaner understands, on Windows, in the Windows installer and on Linux, with examples.")}
<nav class="jump" aria-label="On this page"><div class="wrap chips">
  <a class="chip-link" href="#guide">Step-by-Step Guide</a>
  <a class="chip-link" href="#windows">Windows</a>
  <a class="chip-link" href="#items">Item IDs</a>
  <a class="chip-link" href="#status">Progress, Logs and Status</a>
  <a class="chip-link" href="#examples">Examples and Exit Codes</a>
  <a class="chip-link" href="#open-a-page">Open a Page or a File</a>
  <a class="chip-link" href="#tools">Tools</a>
  <a class="chip-link" href="#set-up-by-kodiak-cleaner">Set Up by Kodiak Cleaner</a>
  <a class="chip-link" href="#installer">Silent Install</a>
  <a class="chip-link" href="#linux">Linux</a>
  <a class="chip-link" href="#mac">Mac</a>
  <a class="chip-link" href="#internal">Used Internally</a>
</div></nav>

<section class="feature-group" id="guide">
  <div class="wrap">
    <div class="section-head"><span class="eyebrow">Windows</span><h2>Step-by-Step Guide</h2><p class="lead">New to the command line? Follow these steps once and you can clean, fix the registry or run Clean Everything from Command Prompt, Windows Terminal, PowerShell, a script or Task Scheduler.</p></div>
    <ol class="guide-steps reveal">
      <li><h3>Open a Command Window as Administrator</h3><p>Click Start, type <code>Terminal</code> (or <code>cmd</code>, or <code>PowerShell</code>), right-click it and choose Run as Administrator. Most Windows items need administrator rights; without them they're skipped and the output says so.</p></li>
      <li><h3>Type Kodiak From Any Folder</h3><p>In Kodiak Cleaner, turn on Settings &gt; General &gt; Run Kodiak Cleaner From the Command Line, then open a <strong>new</strong> command window and type <code>kodiak /?</code>. Prefer not to? Use the full path instead, in quotes: <code>"C:\\Program Files\\Kodiak Cleaner\\KodiakCleaner.exe" /?</code> (or the portable folder). In PowerShell inside that folder, type <code>.\\KodiakCleaner.exe</code>.</p></li>
      <li><h3>See What's on Your PC</h3><p><code>kodiak /list-items</code> lists every item ID. The two boxes in front of each ID show whether it's ticked on the Cleaner page and whether it's ticked for Clean Everything. The <a href="#items">full list</a> is below too.</p></li>
      <li><h3>Choose What to Clean</h3><ul>
        <li><code>kodiak /clean</code> cleans what's ticked on the Cleaner page; <code>kodiak /clean /items:win.usertemp,chrome.cache</code> cleans just those.</li>
        <li><code>kodiak /deepcleaning</code> cleans your Clean Everything ticks (change them in the Cleaner's Clean Everything window), then fixes the registry.</li>
        <li><code>kodiak /deepcleaning /all</code> cleans every item and runs every registry check. Leave items out with <code>/remove:</code>, for example <code>/remove:task.eventlogs,registry</code>, or add ones with <code>/add:</code>.</li>
        <li><code>kodiak /registry /scan-only</code> only lists registry issues; <code>kodiak /registry</code> fixes them, backed up first.</li>
        <li><code>kodiak /scan /deepcleaning /report /open</code> shows what Clean Everything would free and the registry issues it would fix, changes nothing, and opens a detailed HTML report. <code>/scan</code> works the same with <code>/clean</code>'s ticks or <code>/items:</code>, and <code>/report</code> works on real cleanings too.</li>
      </ul></li>
      <li><h3>Watch It Work</h3><p>It never asks a question or opens a window. Each step is printed as it goes, and the last line says when it's finished:</p>
<pre><code>Clean Everything (everything, /all): 182 items, then 15 registry checks.
Nothing will ask a question or open a window. Please wait until it says it's finished.

Step 1 of 2: cleaning 182 items. Windows' own tasks (Storage Sense, Disk Cleanup items, DISM) can take several minutes each.
[1/182] Windows: Memory Dumps...
        Removed 3 files, 412 MB freed
[2/182] Google Chrome: Cookies...
        Skipped: close Google Chrome first (chrome.exe is running)
...
Step 2 of 2: checking the registry (...). Each fix is backed up to a .reg file first.
Fixed 27 registry issues from the command line. Backup: ...

Clean Everything finished.</code></pre></li>
      <li><h3>Check the Result</h3><p>The exit code says how it went: <code>0</code> done, <code>1</code> done with some failures, <code>2</code> a wrong switch or unknown ID. In Command Prompt type <code>echo %ERRORLEVEL%</code> afterwards; in PowerShell, <code>$LASTEXITCODE</code>. Every run also ends with a short report (what was freed, the biggest items, registry issues and any problems), and everything is written to its run log in the Logs folder's Runs folder.</p></li>
      <li><h3>Run It on a Schedule (Optional)</h3><p>Kodiak Cleaner's own Schedule button on the Cleaner page is the easy way. For your own task in Task Scheduler: Create Task, tick Run with Highest Privileges, and add an action with Program <code>C:\\Program Files\\Kodiak Cleaner\\KodiakCleaner.exe</code> and Arguments such as <code>/deepcleaning /all /remove:task.eventlogs</code>.</p></li>
    </ol>
    <div class="card pad mt-xl reveal"><span class="icon">${icons.info}</span><h3>If Something Goes Wrong</h3><ul>
      <li><strong>'kodiak' is not recognized</strong>: turn the setting on, then open a new window (windows opened before don't see the change). The full path always works.</li>
      <li><strong>Unknown item(s)</strong>: an ID is misspelled or that program isn't installed on this PC. Nothing was cleaned; check <code>/list-items</code>.</li>
      <li><strong>Skipped: needs administrator</strong>: run the command window as administrator.</li>
      <li><strong>Skipped: close … first</strong>: that browser or program is open, so its files are left alone. Close it and run again.</li>
      <li><strong>Nothing happens and no output</strong>: started from Run or a shortcut there's no console, so the output goes to the activity log instead.</li>
      <li><strong>A path with spaces</strong> needs quotes around it, as in the examples.</li>
    </ul></div>
  </div>
</section>

<section class="feature-group" id="windows">
  <div class="wrap">
    <div class="section-head"><span class="eyebrow">Windows</span><h2>Switches</h2><p class="lead">These run with no window: clean, scan or fix the registry, list what's there, and uninstall programs. The result is written to the Command Prompt or PowerShell window you started it from, and to the activity log. Run <code>KodiakCleaner.exe /help</code> to see them on your PC, or open Settings &gt; Command Line in the app.</p></div>
    ${table("Windows command-line switches", cliCommands)}
    <div class="card pad mt-xl reveal"><span class="icon">${icons.info}</span><h3>Good to Know</h3><ul>
      <li>Open Command Prompt or PowerShell in the folder that holds <code>KodiakCleaner.exe</code> (<code>C:\\Program Files\\Kodiak Cleaner</code> when installed, or the portable folder), or type its full path.</li>
      <li>Switches start with <code>/</code> or <code>-</code>, and take their value after <code>:</code> or <code>=</code>, so <code>/items:ID</code> and <code>-items=ID</code> are the same.</li>
      <li>Turn on Settings &gt; General &gt; Run Kodiak Cleaner From the Command Line and you can type <code>kodiak</code> instead, from any folder, in Command Prompt, Windows Terminal or PowerShell (open a new window first). <code>kodiak</code> waits for Kodiak Cleaner to finish, so <code>%ERRORLEVEL%</code> works straight away.</li>
      <li>Every item has its own ID, listed <a href="#items">below</a>, by <code>/help</code> (or <code>/?</code>) and by <code>/list-items</code> on your PC. Use them with <code>/items:</code>, <code>/add:</code> and <code>/remove:</code>. <code>/list-programs</code> lists program names and product codes.</li>
      <li>Run it as administrator to clean, fix or uninstall anything shared by all users. Nothing asks for the rights from here; without them, those items are left as they are.</li>
      <li>Items with a caution never run with <code>/clean</code>; only <code>/deepcleaning</code> runs them. Leftovers after an uninstall are only removed from the Programs page.</li>
      <li>Hiding a tool in Settings &gt; Tools only takes it off the sidebar. The command line, scheduled cleanings and Clean When Windows Starts keep working.</li>
    </ul></div>
  </div>
</section>

<section class="feature-group" id="items">
  <div class="wrap">
    <div class="section-head"><span class="eyebrow">Windows</span><h2>What Can Be Cleaned: Every Item ID</h2><p class="lead">Every Cleaner item and every registry check has its own ID, so you can name exactly what to clean. Program and browser items only exist on a PC where that program is installed; <code>/help</code> and <code>/list-items</code> show the ones on yours.</p></div>
    <div class="grid cols-2">
      <div class="card reveal"><span class="icon">${icons.check}</span><h3>What You Can Do From the Command Line</h3><ul>
        <li><code>/clean</code> cleans the items ticked on the Cleaner page, or just the IDs in <code>/items:</code>. Items with a caution are always skipped.</li>
        <li><code>/deepcleaning</code> cleans your Clean Everything ticks; <code>/all</code> cleans every item below and runs every registry check. Add or take out any ID with <code>/add:</code> and <code>/remove:</code>, caution items included.</li>
        <li><code>/registry</code> runs the registry checks on their own (or the ones in <code>/categories:</code>), with <code>/scan-only</code> to change nothing.</li>
        <li><code>/scan</code> measures any of these without changing anything and says what a cleaning would free; <code>/report</code> saves every item, file and registry issue as an HTML, log or text report.</li>
        <li>Every registry fix and every registry list (such as the Run box history) is backed up to a .reg file first. Files go to the Recycle Bin where Windows allows it.</li>
      </ul></div>
      <div class="card reveal"><span class="icon">${icons.info}</span><h3>What It Can't Do</h3><ul>
        <li>The Downloads folder items are only cleaned with <code>/downloads</code> (or named in <code>/add:</code>), even with <code>/all</code>, because they're your own files and don't go to the Recycle Bin.</li>
        <li>Items that need administrator rights are skipped when it isn't run as administrator. They're marked Admin below.</li>
        <li>The tools (Duplicate Finder, Large Files, Drive Wiper, Uninstall leftovers and the rest) only run in the window, because each one needs you to choose what goes.</li>
        <li>A browser or program that's open is skipped for its own items, so its files aren't damaged. Close it first.</li>
        <li>Nothing outside this list is ever touched: no custom files or folders, and nothing in Windows' own folders beyond the items named here.</li>
      </ul></div>
    </div>
    <h3 class="mt-xl">Registry Checks</h3>
    <p><code>${cleanItems.allRegistry}</code> stands for all of them. Each fix is backed up to a .reg file first.</p>
    <div class="table-wrap reveal" tabindex="0" role="region" aria-label="Registry check IDs"><table class="cli"><thead><tr><th scope="col">ID</th><th scope="col">Registry Check</th></tr></thead><tbody>
      ${cleanItems.registry.map((r) => `<tr><td><code>${r.id}</code></td><td>${r.name}</td></tr>`).join("")}
    </tbody></table></div>
    ${[...new Set(cleanItems.items.map((i) => i.group))].map((g) => `<h3 class="mt-xl">${g}</h3>
    <div class="table-wrap reveal" tabindex="0" role="region" aria-label="${g} item IDs"><table class="cli items"><thead><tr><th scope="col">ID</th><th scope="col">Item and What It Cleans</th><th scope="col">Clean Everything</th></tr></thead><tbody>
      ${cleanItems.items.filter((i) => i.group === g).map((i) => `<tr><td><code>${i.id}</code></td><td><strong>${i.name}</strong><br>${i.description}${[
        i.caution ? `<br><span class="muted">Caution: ${i.caution}</span>` : "",
        i.admin ? `<br><span class="muted">Admin: needs administrator rights.</span>` : "",
        i.whenInstalled ? `<br><span class="muted">Listed only when the program is installed.</span>` : "",
      ].join("")}</td><td>${i.deep ? "Recommended" : i.downloads ? "Only with <code>/downloads</code>" : `Not recommended: ${i.leftOut}`}</td></tr>`).join("")}
    </tbody></table></div>`).join("")}
  </div>
</section>

<section class="feature-group" id="status">
  <div class="wrap">
    <div class="section-head"><span class="eyebrow">Windows</span><h2>Watch It Work: Progress, Logs and Status</h2><p class="lead">Every cleaning without a window (the command line, scheduled cleanings, Clean When Windows Starts and the jump list) writes each item and its result, with the time, to its own log in <code>Documents\\Kodiak Cleaner\\Logs\\Runs</code> (kept for Settings &gt; General &gt; Keep Reports and Logs For, 90 days unless you choose fewer), and a moving Kodiak Cleaner icon by the clock shows what it's cleaning; right-click it to open the log or stop after the current item. Type <code>KodiakCleaner.exe /status</code> in any terminal to ask a running Kodiak Cleaner what it's doing.</p></div>
    <div class="card reveal"><span class="icon">${icons.terminal}</span><h3>What You See in the Terminal</h3><pre><code>${pre(cliRunSample)}</code></pre></div>
    ${table("Output and log switches", cliRunOptions, "Switch")}
  </div>
</section>

<section class="feature-group" id="examples">
  <div class="wrap">
    <div class="section-head"><span class="eyebrow">Windows</span><h2>Examples and Exit Codes</h2><p class="lead">Kodiak Cleaner is a window program, so Command Prompt doesn't wait for <code>KodiakCleaner.exe</code> (the <code>kodiak</code> command does). Use <code>start /wait</code> and then <code>%ERRORLEVEL%</code>, or <code>Start-Process</code> with <code>-Wait -PassThru</code> in PowerShell and read <code>ExitCode</code>.</p></div>
    <div class="grid cols-2">
      <div class="card reveal"><span class="icon">${icons.terminal}</span><h3>Examples</h3>${cliExamples.map(([t, c]) => `<p>${t}:</p><pre><code>${pre(c)}</code></pre>`).join("")}</div>
      <div class="card reveal"><span class="icon">${icons.list}</span><h3>Exit Codes</h3><ul class="exit-codes">${exitCodes.map(([n, d]) => `<li><code>${n}</code> ${d}</li>`).join("")}</ul></div>
    </div>
  </div>
</section>

<section class="feature-group" id="open-a-page">
  <div class="wrap">
    <div class="section-head"><span class="eyebrow">Windows</span><h2>Open a Page or a File</h2><p class="lead"><code>KodiakCleaner.exe --page=KEY</code> opens Kodiak Cleaner on a page, or brings the open window there. A tool hidden in Settings &gt; Tools still opens. For example, <code>KodiakCleaner.exe --page=rename</code> opens Mass Rename.</p></div>
    <div class="grid cols-2">
      <div><h3>Pages</h3>${keys("Pages that --page= opens", cliPages)}</div>
      <div><h3>Settings Pages</h3>${keys("Settings pages that --page= opens", cliSettingsPages)}</div>
    </div>
    <div class="card pad mt-xl reveal"><span class="icon">${icons.archive}</span><h3>Open a File</h3><p>Give the full path of an archive or disc image, such as <code>KodiakCleaner.exe "D:\\Downloads\\disc.iso"</code>, and it opens in Archives and Discs. Open With and dropping a file on <code>KodiakCleaner.exe</code> do the same.</p></div>
    <h3 class="mt-xl">How It Opens</h3>
    <p>Add one of these to choose how this start opens, with or without <code>--page=</code>. When Kodiak Cleaner is already open, they leave it as it is.</p>
    ${table("Switches that choose how Kodiak Cleaner opens", cliOpen, "Switch")}
  </div>
</section>

<section class="feature-group" id="tools">
  <div class="wrap">
    <div class="section-head"><span class="eyebrow">Windows</span><h2>Tools</h2><p class="lead">Every tool has a command named after its page key (the word <code>--page=</code> takes). With nothing after the key it only looks: it lists or reports and changes nothing. Changes are words you type after the key, such as <code>on</code>, <code>off</code> or <code>remove</code>, and follow the same rules as the window: registry changes are backed up to a .reg file first, removed files go to the Recycle Bin, and Windows' own entries are refused. Add <code>/json</code> to a list for JSON instead of columns.</p></div>
    ${table("Tool commands", cliTools)}
    <div class="card pad mt-xl reveal"><span class="icon">${icons.info}</span><h3>Good to Know</h3><ul>
      <li>Tool commands start with one <code>/</code> or <code>-</code>, never <code>--</code>: <code>--startup</code> and <code>--page=startup</code> mean something else.</li>
      <li>Erasing an entire drive (Drive Wiper), writing a USB drive (USB Writer) and removing drivers (Driver Cleaner) stay in the window, with their checks.</li>
      <li>Every change is written to the activity log, and longer jobs (a duplicate search, a free-space wipe, a disc burn) get a run log, the progress bar and <code>/status</code> like a cleaning.</li>
    </ul></div>
  </div>
</section>

<section class="feature-group" id="set-up-by-kodiak-cleaner">
  <div class="wrap">
    <div class="section-head"><span class="eyebrow">Windows</span><h2>Set Up by Kodiak Cleaner</h2><p class="lead">Kodiak Cleaner adds these to Windows itself, for Clean When Windows Starts, the jump list, scheduled cleanings, the Scheduled Update Check and Update History's daily check. They run with no window, and work typed by hand too.</p></div>
    ${table("Switches Kodiak Cleaner sets up", cliSetUp)}
  </div>
</section>

<section class="feature-group" id="installer">
  <div class="wrap">
    <div class="section-head"><span class="eyebrow">Windows Installer</span><h2>Silent Install and Uninstall</h2><p class="lead">The installer is a standard Windows Installer (MSI) file, so the usual <code>msiexec</code> options work, for example to install Kodiak Cleaner on many PCs with no questions. Run these in Command Prompt or PowerShell as administrator, from the folder that holds the installer. The installer puts Kodiak Cleaner in Program Files for everyone on the PC.</p></div>
    ${table("Windows installer options", msiOptions)}
    <div class="card pad mt-xl reveal"><span class="icon">${icons.package}</span><h3>Portable Copy</h3><p>The Portable ZIP needs no install: extract it anywhere and run <code>KodiakCleaner.exe</code>, so every switch above works from that folder. See <a href="/download/">Download</a> for every file.</p></div>
  </div>
</section>

<section class="feature-group" id="linux">
  <div class="wrap">
    <div class="section-head"><span class="eyebrow">Linux</span><h2>Kodiak Cleaner for Linux</h2><p class="lead">These run with no window and print the result. <code>kodiak-cleaner</code> is the command the DEB package installs. With the AppImage, type the path of the <code>.AppImage</code> file in its place, followed by the same arguments.</p></div>
    ${table("Linux command-line arguments", linuxCommands)}
    <p class="muted mt-xl">Started with anything else, or nothing, Kodiak Cleaner for Linux opens its window. <a href="/linux/">More about the Linux edition</a>.</p>
  </div>
</section>

<section class="feature-group" id="mac">
  <div class="wrap narrow">
    <div class="card pad reveal"><span class="icon">${icons.laptop}</span><h2>Kodiak Cleaner for Mac</h2><p>The Mac edition has no command-line arguments yet. Open it from Applications or Launchpad. <a href="/mac/">More about the Mac edition</a>.</p></div>
  </div>
</section>

<section class="feature-group" id="internal">
  <div class="wrap">
    <div class="section-head"><span class="eyebrow">Windows</span><h2>Used Internally</h2><p class="lead">Kodiak Cleaner passes these to itself. They're listed so nothing is hidden, but you don't need to type them.</p></div>
    ${table("Arguments Kodiak Cleaner uses internally", cliInternal, "Argument")}
  </div>
</section>`;
  return {
    id: "commandline",
    path: "/command-line/",
    out: "command-line/index.html",
    title: "Command Line",
    seoTitle: "Kodiak Cleaner Command Line Switches and Silent Install",
    description: "Every Kodiak Cleaner command-line switch: clean, scan with reports, registry and uninstall with no window, --page=, exit codes, silent MSI install and Linux.",
    body,
  };
}
