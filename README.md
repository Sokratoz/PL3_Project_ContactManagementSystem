# Contact Management System (F# / .NET 8 / Windows Forms)

A desktop Contact Management System built in F# with .NET 8 (`net8.0-windows`), Windows Forms, GDI+ glassmorphism UI, and atomic JSON/CSV persistence.

## Features

- Add, edit, and delete contacts with confirmation and optional profile photos.
- Live search by name, phone number, or across all fields (`All fields` / `Name` / `Phone`).
- UTF-8 CSV import and export (supporting Arabic/English text, quoted commas, and multiline fields).
- Statistics dashboard with total counts, weekly additions chart, and top email domains.
- Themes (`Light`, `Dark`, `Dynamic` time-of-day backgrounds), accent colors, and 60fps animations toggle.
- Live clock and async Open-Meteo weather card with offline fallback.

## Build and Run

```powershell
dotnet build
dotnet run
```

## Project Structure

- `Domain.fs`: Immutable domain types (`Contact`, `Theme`, `Page`, `AppSettings`, `Defaults`).
- `ContactService.fs`: Pure validation, CRUD operations, search, and statistics functions.
- `Persistence.fs`: Atomic JSON storage, legacy migration, image management, and RFC 4180 CSV import/export.
- `Controls.fs`: Custom double-buffered GDI+ controls, icons, glass cards, and animations.
- `Program.fs`: Page rendering (`Contacts`, `Add Contact`, `Statistics`, `Settings`), weather fetch, and `main` entry point.
- `PL3_Project_Contact Management System.fsproj`: .NET 8 Windows Forms project configuration and asset includes.

## Data Storage

Application data (`contacts.json`, `settings.json`, and `images/`) is stored in:

```text
%LocalAppData%\ContactManagementSystem
```
