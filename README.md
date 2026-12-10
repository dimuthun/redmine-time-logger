<p align="center">
  <img src="src/RedmineTimeLogger/Assets/redmine-logo.png" width="96" alt="Redmine logo">
</p>

<h1 align="center">Redmine Time Logger</h1>

<p align="center">
  A fast Windows desktop app for logging, reviewing and bulk-importing your Redmine time entries.
  <br>
  <sub>WPF · .NET 10 · no third-party dependencies</sub>
</p>

---

Logging time through the Redmine web UI takes a lot of clicks: open the issue, click *Log time*, fill in the form, save, and repeat for every task, every day. **Redmine Time Logger** reduces that to a single form. You pick a task, type the hours and press **Ctrl+Enter**. You can also see at a glance which days are still missing time, and import a whole month from a CSV file.

![Log Time](docs/screenshots/log-time.png)

> All screenshots use made-up sample data.

## Contents

- [Features](#features)
- [Screenshots](#screenshots)
- [Requirements](#requirements)
- [Getting started](#getting-started)
- [Using the app](#using-the-app)
  - [Log Time](#log-time)
  - [My Entries](#my-entries)
  - [CSV Import](#csv-import)
  - [Settings](#settings)
- [CSV format](#csv-format)
- [Security and privacy](#security-and-privacy)
- [How it works](#how-it-works)
- [Project structure](#project-structure)
- [Troubleshooting](#troubleshooting)
- [Credits](#credits)

## Features

**Log time quickly**
- Pick a project and task from your open issues, or type an issue number such as `1234` or `#1234`.
- Leave the project empty to choose from **all issues assigned to you**, across every project.
- Hours accept `1.5`, `1,5`, `1:30`, `1h30m` or `90m`. Quick buttons fill in 0.5, 1, 2, 4 or 8, and **Rest of day** fills in whatever is left to reach 8 h.
- **Ctrl+Enter** logs the entry. The task stays selected, so you can log the next entry straight away.
- A day panel shows what you have already logged, with a progress bar towards 8 h.
- **Recent tasks** lists the tasks from the last 45 days. Double-click one to reuse it.

**Review your time**
- Pick a date range, or use quick ranges: today, yesterday, this week, last week, this month, last month.
- Group by **Day**, **Project**, **Task** or **Project + Day**.
- Summary tiles show total hours, entries, days logged, weekdays not logged and the average per day.
- **Weekdays with nothing logged are shown in red**, so gaps are easy to spot before month end.
- **Edit** an entry's date, task, hours, activity or comment, or **delete** entries. Double-click, right-click, or use **Enter**/**F2** and **Del**.
- Export entries to a CSV file that can be imported again.

**Light and dark themes**
- Switch with the ☀/☾ button in the top-right corner. The whole app, including the Windows title bar, changes instantly.
- Your choice is remembered. Until you pick one, the app follows your Windows *app mode* setting.

**Bulk import from CSV**
- Import a whole month in one go.
- Every row is checked before anything is sent. Rows **already in Redmine are detected** and skipped.
- Fix mistakes directly in the grid, re-validate, then import. You can watch progress and cancel at any time.
- Imported rows are never sent twice. Failed rows show Redmine's error message and can be retried.

## Screenshots

| Log Time | My Entries |
|---|---|
| [![Log Time](docs/screenshots/log-time.png)](docs/screenshots/log-time.png) | [![My Entries](docs/screenshots/my-entries.png)](docs/screenshots/my-entries.png) |
| **CSV Import** | **Settings** |
| [![CSV Import](docs/screenshots/csv-import.png)](docs/screenshots/csv-import.png) | [![Settings](docs/screenshots/settings.png)](docs/screenshots/settings.png) |

## Requirements

- **Windows 10 or 11**
- Nothing else, if you use the self-contained download. Otherwise, the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) to run the small build, or the .NET 10 SDK to build from source.
- A Redmine server with the **REST API enabled** (*Administration → Settings → API → Enable REST web service*), and your personal **API access key**.

## Getting started

### Download (easiest)

Get the latest version from the **[Releases page](https://github.com/dimuthun/redmine-time-logger/releases/latest)**:

| File | Use it if… |
|---|---|
| `RedmineTimeLogger-vX.Y.Z-win-x64.zip` | you just want it to run. Self-contained, so nothing else needs to be installed (~57 MB). |
| `RedmineTimeLogger-vX.Y.Z-win-x64-framework-dependent.zip` | you already have the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (~0.2 MB). |

Unzip it anywhere and run `RedmineTimeLogger.exe`. The exe isn't code-signed, so Windows SmartScreen may warn you on first launch. Click **More info → Run anyway**. You can check a download against `SHA256SUMS.txt` with `Get-FileHash <file>.zip`.

### Run from source

```powershell
git clone https://github.com/dimuthun/redmine-time-logger.git
cd redmine-time-logger
dotnet run --project src/RedmineTimeLogger
```

### Build a standalone executable

```powershell
# Small single-file exe (needs the .NET 10 Desktop Runtime installed)
dotnet publish src/RedmineTimeLogger -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish

# Fully self-contained exe (no runtime needed, larger file)
dotnet publish src/RedmineTimeLogger -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish
```

Then run `publish\RedmineTimeLogger.exe`. You can pin it to the taskbar or Start menu.

### First launch

1. The app opens on the **Settings** tab.
2. Enter your Redmine URL, for example `https://redmine.example.com`.
3. Enter your API access key. In Redmine, open **My account**, then find **API access key** in the right-hand sidebar and click **Show**.
4. Click **Save & Connect**. The header shows a green dot with your name once you're connected.
5. Optionally, choose a **Default activity**.

From then on, the app connects automatically when it starts.

## Using the app

### Log Time

| Step | What to do |
|---|---|
| **Project** | Pick a project. Leave it empty to list every open issue assigned to you. |
| **Task** | Pick an issue, or type its number. Untick **Assigned to me** to see all open issues in the project. |
| **Date** | Use the date picker, `‹`/`›` to move a day, or **Today**/**Yesterday**. |
| **Hours** | Type a value or use the quick buttons. **Rest of day** = 8 h minus what is already logged. |
| **Activity** | Pre-selected with your default activity. |
| **Comment** | Optional, up to 1024 characters. |
| **Log** | Click **Log time** or press **Ctrl+Enter**. |

Tips:
- Double-click a row under **Recent tasks** to fill in its project, task and activity.
- Double-click an entry in the day panel to copy it, including its comment, for example to log the same work on another day.
- To fix a mistake, select an entry in the day panel and click **Edit…** or **Delete**. You can also right-click it, or press **Enter** or **Del**.
- The day panel and recent tasks refresh by themselves after every log or delete.

### My Entries

1. Choose a range (or a **Quick range** button), an optional project, and how to group the results.
2. The **Summary** list on the left shows each group's hours. Select one or more rows to filter the entries on the right.
3. Under **Day** grouping, every day in the range is listed. Weekends are greyed out, and **weekdays with nothing logged are red**.
4. **Edit** an entry by double-clicking it, pressing **Enter**/**F2**, clicking **Edit…**, or right-clicking → **Edit…**. You can change the date, task (or project-only), hours, activity and comment. After saving, the app reads the entry back from Redmine to confirm the change applied.
5. **Delete** by selecting entries (Ctrl+click or Shift+click for several), then pressing **Del** or clicking **Delete selected**. You'll be asked to confirm.
6. Use **Export CSV…** to save the entries currently shown.

> **Tip:** export last month, adjust the dates and hours in Excel, then import it as a starting point for this month.

### CSV Import

1. Click **Save template…** for a starter file, or use your own (see [CSV format](#csv-format)).
2. Click **Open CSV…**. Every row is checked, and each one gets a status:

   | Status | Meaning |
   |---|---|
   | **Ready** | Valid, and will be imported |
   | **Error** | Something needs fixing. Hover over the row or read the *Message* column. |
   | **Already logged** | An entry with the same date, task, hours and comment already exists in Redmine |
   | **Imported** | Created in Redmine. The message shows the new entry id. |
   | **Failed** | Redmine rejected it, for example because the issue is closed or you lack permission |

3. Edit any cell to fix a problem, then click **Re-validate**. Untick a row to skip it.
4. Click **Import to Redmine**, confirm the total, and watch the progress bar. **Cancel** stops the import. Rows not yet sent stay **Ready**.

**Skip rows already logged** is on by default, so importing the same file twice won't create duplicates.

### Settings

| Setting | Description |
|---|---|
| Redmine URL | Base address of your Redmine, for example `https://redmine.example.com` or `https://example.com/redmine` |
| API access key | Your personal key. It is stored encrypted (see [Security and privacy](#security-and-privacy)). |
| Only show projects I'm a member of | Hides public projects you don't work on. If you have no memberships (some admin accounts), all projects are shown. |
| Default activity | Used for new entries, and for CSV rows with an empty Activity column. If unset, Redmine's own default activity is used. |
| Theme | Not on this page: use the ☀/☾ button in the top-right corner of the window. Saved automatically. |

## CSV format

The first row must be a header. Column names are case-insensitive, and the columns can be in any order.

| Column | Required | Accepted values | Also accepted as a header |
|---|---|---|---|
| `Date` | ✔ | `2026-12-01` is recommended. `2026/12/01` and dates in your Windows date format also work. | `spent_on`, `day` |
| `Issue` | Issue **or** Project | `1234` or `#1234` | `issue_id`, `task`, `ticket` |
| `Project` | Issue **or** Project | project identifier, name or numeric id. Ignored when an Issue is given. | `project_id` |
| `Hours` | ✔ | `1.5`, `1,5`, `1:30`, `1h30m`, `90m`, up to 24 | `time`, `spent`, `duration` |
| `Activity` | | activity name or id. Empty uses the default. | `activity_id` |
| `Comment` | | free text | `comments`, `description`, `notes` |

Comma, semicolon and tab separators are detected automatically. Quoted fields, including ones that contain commas or line breaks, are supported. Files saved by Excel work as-is.

Example:

```csv
Date,Issue,Project,Hours,Activity,Comment
2026-12-01,4521,,6.5,Development,Login page layout
2026-12-01,,internal,1:30,,Sprint planning
2026-12-02,#3870,,8,Development,"Notification channels, permission prompt"
```

## Security and privacy

- **Your API key never leaves your machine** except in requests to your own Redmine server, sent in the `X-Redmine-API-Key` header.
- The key is encrypted with **Windows DPAPI** (current-user scope) before it is saved. Other Windows users can't decrypt it, and neither can anyone who copies the file to another machine.
- Settings are stored in `%APPDATA%\RedmineTimeLogger\settings.json`. Delete that file to reset the app.
- The app collects no data and has no telemetry. It only talks to the Redmine URL you configure.
- Use an `https://` URL so that your key and data are encrypted in transit.

## How it works

The app uses the standard [Redmine REST API](https://www.redmine.org/projects/redmine/wiki/Rest_api) with JSON:

| Purpose | Endpoint |
|---|---|
| Check the connection and load your project memberships | `GET /users/current.json?include=memberships` |
| Projects | `GET /projects.json` |
| Activities | `GET /enumerations/time_entry_activities.json` |
| Open issues (all, or assigned to you) | `GET /issues.json?status_id=open[&project_id=…][&assigned_to_id=me]` |
| Issue subjects for display | `GET /issues.json?issue_id=1,2,3&status_id=*` |
| Your time entries | `GET /time_entries.json?user_id=me&from=…&to=…` |
| Log time | `POST /time_entries.json` |
| Edit an entry (then read it back to confirm) | `PUT /time_entries/{id}.json`, `GET /time_entries/{id}.json` |
| Delete an entry | `DELETE /time_entries/{id}.json` |

Lists are fetched page by page (100 items per request). When an issue is given, only `issue_id` is sent and Redmine works out the project from the issue.

## Project structure

```
src/RedmineTimeLogger/
├── Assets/              app icon and logo
├── Models/
│   ├── RedmineModels.cs   API data types (projects, issues, time entries, …)
│   └── ViewModels.cs      UI rows (recent tasks, summary rows, CSV rows)
├── Services/
│   ├── RedmineClient.cs   REST API client (paging, error messages)
│   ├── AppState.cs        shared connection state and cached reference data
│   ├── CsvService.cs      CSV reading, checking, duplicate detection, export
│   ├── Parsers.cs         hours / date / issue-number parsing
│   └── Settings.cs        settings file and DPAPI key encryption
├── Themes/
│   ├── Colors.Light.xaml  light palette ┐ same keys, swapped at runtime
│   ├── Colors.Dark.xaml   dark palette  ┘ by Services/ThemeManager.cs
│   └── Theme.xaml         control styles (all brushes via DynamicResource)
├── Views/               the four tabs (Log Time, My Entries, CSV Import, Settings)
└── MainWindow.xaml      header, navigation, status bar
```

Set the environment variable `REDMINE_TIME_LOGGER_SETTINGS_DIR` to point the app at a different settings folder. This is useful for testing without touching your real configuration.

## Troubleshooting

| Problem | Fix |
|---|---|
| **Unauthorized (401)** | The API key is wrong, or the REST API is disabled. Ask an admin to enable it (*Administration → Settings → API*). |
| **"Returned an HTML page instead of JSON"** | The URL points to a login page or proxy, not to Redmine itself. Use the address you see in the browser when Redmine is open, for example `https://example.com/redmine`. |
| **Forbidden (403) when logging** | You lack the *Log spent time* permission on that project, or the issue is closed or locked. |
| **"The entry wasn't changed" after editing** | Redmine accepted the request but kept the old values. The entry is usually locked, for example because it's part of a submitted or approved timesheet, or your role can't edit it. |
| **"Activity is not included in the list"** | That activity is disabled for the project. Pick another one. |
| **An issue is missing from the Task list** | The list shows open issues only. Untick *Assigned to me*, or simply type the issue number. |
| **SSL / certificate error** | Your Redmine uses a certificate Windows doesn't trust, for example a self-signed one. Install the company root certificate in Windows. |
| **Dates in a CSV are read wrongly** | Use `yyyy-MM-dd` (e.g. `2026-12-01`). It can't be mistaken for another date, whatever your Windows date format. |

## Credits

Redmine logo © 2009 Martin Herr, licensed under [CC BY-SA 2.5](https://creativecommons.org/licenses/by-sa/2.5/) ([source](https://www.redmine.org/projects/redmine/wiki/Logo)). This project is not affiliated with or endorsed by the Redmine project.
