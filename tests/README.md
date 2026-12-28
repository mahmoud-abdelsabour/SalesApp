# Dukkan tests

Most of these tests use the app **from the outside**, the way a person does: they open pages, press buttons, download files and compare the result with what was approved. They don't call the app's own classes, so the same tests checked the app before and after it moved to .NET 10 and Entity Framework Core. The `Rules` and `Database` groups do call them, to check many cases quickly.

They never touch the real database. Each group of tests uses its own temporary database (named `DukkanTests_...`), with its own copy of the app where it needs one, and deletes the database at the end.

| Group | What it checks |
|---|---|
| `Pages/PageTests` | Every page, report, Excel file and PDF page on a small fixed shop, in English and Arabic |
| `Pages/YearTests` | Totals, paging and exports on a real-size backup (skipped when the backup isn't on the computer) |
| `Actions` | Sales, stock, records, recycle bin, sign-in, users, roles, settings, the activity log, and every address against every permission |
| `Browser` | The cashier screen, scanning barcodes, printed labels (every barcode is read back from the picture of the label), the invoice form, dialogs, shortcuts, printing, dark mode and script errors, in Microsoft Edge |
| `Rules` | The rules with exact numbers: amounts and rounding, the bars of barcodes, profit, weeks and months, opening hours, how long activity is kept, passwords, Egypt time |
| `Database` | The tables and the starting data are as approved, and every change to the tables has a migration |

## Running them

Needed: SQL Server on this computer (`.`), Microsoft Edge, the .NET 10 SDK, an internet connection (the app loads its libraries from a CDN) and about 1 GB free on this drive.

1. Build `Dukkan.sln` in Visual Studio. The tests run what is in `bin`, and stop if the code is newer than the build.
2. From this folder:

   ```
   dotnet test --project Dukkan.Tests
   ```

It takes 4 to 6 minutes. One group only: add `--filter-namespace Dukkan.Tests.Actions` (or `.Pages`, `.Browser`, `.Rules`, `.Database`).

## On GitHub

`.github/workflows/tests.yml` builds the app and runs everything except `YearTests` on every push to `main` and every pull request, with LocalDB as the SQL Server. When a page differs, the new texts are attached to the run as `received`.

## When a page changes

The test shows the first differences and writes the new text to `Dukkan.Tests/Received`, next to the approved one in `Dukkan.Tests/Approved`.

- **Not intended:** it's a bug; fix the app.
- **Intended:** run the tests with `DUKKAN_APPROVE=1` (each new text is shown as a skipped test), read the changed files in Git, then run once more without it: everything must pass.

  ```
  $env:DUKKAN_APPROVE = 1; dotnet test --project Dukkan.Tests; $env:DUKKAN_APPROVE = $null
  ```

## When unrelated tests fail with timeouts or error 500

The computer is probably short of memory, not the app broken: SQL Server gives up its memory to other programs and queries time out. Look for "insufficient system memory" in SQL Server's error log, close what you don't need (browsers, a second Visual Studio), and run again.

## After adding a migration

The other tests create their databases from `Approved/Database/tables.txt`. Build the solution, then approve the new text as described above, for this test only (`--filter-namespace Dukkan.Tests.Database`), before running the rest. The year tests add migrations newer than the backup to their copy of it by themselves.

## Settings

- `Dukkan.Tests/testsettings.local.json` (not in Git): `{ "yearBackup": "D:\\...\\DukkanDB.bak" }`. SQL Server must be able to read the file. Its approved pages are kept beside it, in `approved-pages`. After a feature that adds data, `DukkanDB` gets the new data too, and a new backup of it replaces this one.
- `DUKKAN_APP`: the folder of a published copy of the app to test, instead of the Debug build.
- `DUKKAN_SQL`: another SQL Server than the one on this computer (`.`), for example `(localdb)\MSSQLLocalDB`. It must run on this computer, because the databases are kept in this folder.
- `DUKKAN_BROWSER`: `chrome` instead of `msedge`.
- `Dukkan.Tests/xunit.runner.json`: `maxParallelThreads` is 1 because several copies at once can use up the memory of a busy computer.
