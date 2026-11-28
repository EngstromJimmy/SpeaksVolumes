<!-- agent-workbench:readme (rewritten by Agent Workbench; delete this line to keep your own text) -->
# Agent memory for this repository

Plain Markdown that any coding agent (Claude Code, Codex, Copilot, Cursor, …) or person can read and edit. Agent Workbench uses the same files, but nothing here needs it to be running.

| Path | What it holds | How to add to it |
|---|---|---|
| `team/decisions.md` | Decisions the whole team follows: conventions, library choices, agreed scope. Read it before changing how things are done. | Append one line at the end: `- YYYY-MM-DD (your name or tool): what was decided and why.` |
| `members/<member>/charter.md` | Who the member is: what it does, what it must not do, its own rules. Written from Agent Workbench. | To play a role, read its charter first. Edit it here to change it for this repository: an edited file is used instead of the app's charter and is no longer rewritten. |
| `members/<member>/history.md` | What one team member (Lead, Developer, Tester, …) learned on this repository: commands that work, traps, where things live. | Read the one for the role you are playing. Keep it short; rewrite lines that turned out wrong. |
| `*.md` in this folder | Project notes, one per file, with a front matter block (`name`, `description`, `type`, `project`). `AGENTS.md` lists them. | Add a file named after the note, for example `build-command.md`, with the same front matter. |
| `team/inbox/` | Decisions proposed during an Agent Workbench run, waiting to be merged into `decisions.md`. | Leave it to the workbench; append to `decisions.md` instead. |

Never store secrets, tokens or anything the code already says. Company-wide preferences that apply to every repository are kept inside Agent Workbench and are not in this folder.
