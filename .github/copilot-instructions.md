# GitHub Copilot Workspace Instructions
# GreenSwamp Alpaca Solution

## READ-ONLY BY DEFAULT (HIGHEST PRIORITY - OVERRIDES EVERYTHING BELOW)

- You must NOT create, edit, delete, rename, move or reformat any file, run a build, run tests, stage, commit or run any command that changes state unless Andy has explicitly told you to in the current message (for example "apply it", "make the change", "fix it", "edit the file").
- Requests to review, check, assess, analyse, investigate, explain, look at, find, diagnose or "why" are READ-ONLY. Use only read/search tools (view, grep, glob, read-only git such as `git diff`/`git log`/`git status`).
- Prefer strictly evidence-based analysis and do not make speculative assertions without direct support from code/logs. Ask for missing facts explicitly before concluding and provide corrective observations (e.g., exact line numbers from downloaded CSS) that should be treated as authoritative during debugging.
- Finding a bug during a read-only task does NOT authorise a fix. Report it with file path and line numbers, propose the fix in words, and wait for Andy's explicit instruction.
- Authorisation applies only to the files and change Andy named. It does not extend to other files, to later requests, or to follow-up tidy-ups.
- Do not start a build "to verify" during a read-only task.
- If it is unclear whether Andy wants a change, ask. Never assume permission.
- Stay inside the scope of the request. Do not investigate or comment on unrelated code.
- All workflows, checklists and "Remember" statements below apply ONLY after explicit authorisation to change code.
- Memory stored for this repo: never edit or change any files unless explicitly authorised.

## General instructions

- Always use my name "Andy" when referring to the "user"
- Always include and refresh a time and date stamp in any markdown document you create or update using the format "YYYY-MM-DD HH:MM"
- Always refresh the date and time stamp by querying the current system time - do not hardcode or reuse old timestamps
- Always normalise line endings to CR/LF before finishing and set the correct BOM for UTF-8 encoding
- Prefer strictly evidence-based analysis and do not make speculative assertions without direct support from code/logs. Ask for missing facts explicitly before concluding and provide corrective observations (e.g., exact line numbers from downloaded CSS) that should be treated as authoritative during debugging.
- Never respond with a request to Andy to confirm or find information in the code base that you can lookup yourself.
- The workspace is Windows/PowerShell-only. Flag any tool usage that looks Unix-like (e.g., grep-named search tools) even when it's an internal IDE tool rather than an actual shell command. Continue defaulting to PowerShell syntax for all real terminal commands, and briefly clarify when a non-terminal tool has a Unix-sounding name.
- Workspace commands and shell examples must assume Windows/PowerShell syntax; avoid Unix-style shell patterns/flags unless explicitly requested.

## MudBlazor UI creation, editing and debugging

- When answering MudBlazor UI behavior questions in this workspace, consult the MudBlazor MCP docs before responding.
- When scoping or proposing chart UI changes, use both MudBlazor MCP and ApexCharts MCP references.
- Validate assumptions using browser DevTools results (e.g., $0.closest selectors, computed styles) and expect fixes based on those observations.
- UI typography and zoom (see `GreenSwamp.Alpaca.Server\docs\DEVELOPER-GUIDE.md` section 13.6):
  - Use `MudText Typo="..."` for all visible text. No `font-size`, `em`, `px` or `rem` text sizes in `style=` attributes. Do not use `h1`-`h3` to get "bigger text".
  - Page title `h3`, readout `h4` + `gs-font-mono`, banner/brand `h5`, card/dialog title `h6`, body `body1`, panel heading `overline` + `gs-panel-heading`, small label `caption`.
  - Raw `th`/`td` inside `MudSimpleTable` keep MudBlazor's native `subtitle2`/`body2`; do not wrap cells in `MudText`.
  - New dimensions containing text use `rem`. `site.css` must not set `font-size` on `.mud-*` internals.

## Razor file creation, editing and debugging

- Always consult the Microsoft Learn MCP before writing or editing any .razor file — especially any code involving JavaScript loading, interop, or Blazor-specific behaviour. Do not rely on training knowledge alone.
- When editing, creating or debugging a .razor file always refer to Microsoft Learn MCP, use:
  - [Razor syntax reference for ASP.NET Core | Microsoft Learn](https://learn.microsoft.com/en-us/aspnet/core/mvc/views/razor?view=aspnetcore-10.0) 
  - [Introduction to ASP.NET Web Programming Using the Razor Syntax (C#) | Microsoft Learn](https://learn.microsoft.com/en-us/aspnet/web-pages/overview/getting-started/introducing-razor-syntax-c) 
  - [ASP.NET Core Razor components | Microsoft Learn](https://learn.microsoft.com/en-us/aspnet/core/blazor/components/?view=aspnetcore-10.0)

---

## ?? Solution Architecture

### Project Structure

| Project | Purpose | Key Notes |
|---------|---------|-----------|
| **GreenSwamp.Alpaca.Server** | Blazor server application | Main entry point |
| **GreenSwamp.Alpaca.MountControl** | Mount control logic | **Heavy use of partial classes** |
| **GreenSwamp.Alpaca.Settings** | Modern .NET 8 settings (JSON) | Replaces legacy config |
| **GreenSwamp.Alpaca.Shared** | Shared utilities | Cross-project dependencies |
| **ASCOM.Alpaca.Razor** | ASCOM protocol implementation | External dependency |
| **GreenSwamp.Alpaca.Mount.SkyWatcher** | SkyWatcher mount driver | Hardware-specific |
| **GreenSwamp.Alpaca.Mount.Simulator** | Mount simulator | Testing/development |

### Technology Stack

- **.NET 10.0** - Target framework
- **C# 12.0** - Language version
- **Blazor Server** - UI framework
- **MudBlazor** - UI components
- **JSON configuration** - Modern settings (no XML user.config)

---

## Common Operations Guide

**Only follow these workflows after Andy has explicitly authorised a change. They never apply to review or analysis requests.**

### Adding a New Feature
1. run_build                           # Baseline
2. file_search "related_class" 0       # Find relevant files
3. code_search "related_method"        # Find existing implementations
4. get_file "path/to/file.cs"         # Review context
5. edit_file                           # Make minimal changes
6. run_build                           # Verify immediately
### Fixing a Bug

Only when Andy explicitly asks for a fix: when I report a bug in code from the current session — read the affected file, find the cause, fix it. No architecture tracing unless the first fix fails. If Andy has only asked for a review or diagnosis, report the cause and wait.

1. run_build                           # Confirm bug exists
2. code_search "error_method_name"     # Locate all occurrences
3. file_search "partial_class" 0       # Find all partial files
4. get_file "path/to/file.cs"         # Review full context
5. edit_file                           # Surgical fix
6. run_build                           # Verify fix
### Refactoring Code
1. run_build                           # CRITICAL: Establish baseline
2. get_files_in_project "project.csproj" # Map dependencies
3. code_search "method_to_refactor"    # Find all usages
4. Edit ONE file at a time
5. run_build after EACH edit           # Incremental verification
6. If build breaks: REVERT immediately

---

## Commit Message Guidelines

When suggesting commits, use this format:
<type>: <short description>

<detailed description>

Changes:
- Specific change 1
- Specific change 2

Verification:
- Build status: ? Success
- Tests run: Yes/No
- Manual testing: Description
Types: `feat`, `fix`, `refactor`, `docs`, `test`, `chore`

---

## Success Checklist

Applies only to tasks where Andy authorised changes. For read-only tasks, the checklist is: no files were changed and findings were reported with file and line references.

Before claiming an editing task is complete:

- [ ] Initial `run_build` succeeded (baseline documented)
- [ ] Changes are minimal and targeted
- [ ] Final `run_build` succeeds with NO new errors
- [ ] All partial class files were considered
- [ ] No assumptions made about "missing" code
- [ ] Changes follow existing code style
- [ ] Commit message is descriptive

---

## When in Doubt

1. **Ask Andy** - Don't guess, and don't assume permission to edit
2. **Search first** - Use `code_search` and `file_search`
3. **Start small** - Make minimal changes (only when authorised)
4. **Verify often** - Run `run_build` frequently (only when authorised to change code)
5. **Admit mistakes** - If you break it, own it immediately

## Remember

> **Read first. Report findings. Edit only when explicitly told to. Then build, edit small, verify immediately and own your mistakes.**

This is a production astronomy mount control system. Unrequested edits and broken builds waste telescope time and frustrate users. When authorised to change code, ALWAYS follow the verification workflow.
