# Elden: Second-Hand Marketplace with AI-Assisted Listings

A full-stack second-hand marketplace for the Turkish market, built with **ASP.NET Core MVC (.NET 9)** and **SQL Server**. Sellers post car, phone and computer listings with help from an **AI assistant (Google Gemini)** that drafts the listing description and suggests a price; buyers search with category-specific filters and talk to sellers in real time.

Developed as a team project during a software development internship (July–August 2026).

## Highlights

- **AI-generated listing descriptions** with Google Gemini (or a local model through Ollama), guided by a system prompt and real example listings from the same category
- **Hybrid price suggestion:** the price range comes from similar listings in the database (25th–75th percentile); the language model picks a point inside that range and explains it in one sentence. The number stays explainable, and the model can never leave the range.
- **Real-time messaging** between buyer and seller with SignalR, including a typing indicator
- **Location-aware search** using SQL Server `geography` and NetTopologySuite, with category-specific filters for cars, phones and computers
- **Accounts and security:** ASP.NET Core Identity, two-factor login by e-mail code, password reset, account bans
- **Admin panel:** listing moderation, user reports, support requests and ERP invoice monitoring
- **Paid services:** featured listings and extra listing slots, with a cart, a payment step (mock gateway) and invoice export to an ERP system through a retry queue

## Tech Stack

| Area | Technology |
| --- | --- |
| Backend | ASP.NET Core MVC (.NET 9), C# |
| Database | SQL Server, Entity Framework Core, NetTopologySuite (`geography`) |
| AI | Google Gemini API, Ollama (local alternative) |
| Real time | SignalR |
| Identity | ASP.NET Core Identity, Google login, e-mail two-factor codes (MailKit) |
| Images | ImageSharp (four WebP sizes per upload) |
| Frontend | Razor views, vanilla JavaScript, custom CSS design system, Phosphor icons |
| Testing | xUnit (unit and SQL Server integration tests) |
| CI | GitHub Actions with a SQL Server service container |

## How the AI Suggestions Work

**Description:** when a seller asks for help on the listing form, the system collects the listing's details (brand, model, year, condition and so on) and a few descriptions from similar listings. Gemini receives these with a system prompt that sets the tone and format and returns the text as JSON. If the model cannot be reached, no text is invented; the form just shows an error message.

**Price:** similar listings are searched step by step, starting from the narrowest match (same model and storage, or same make, model and close model year) and widening until there are enough examples. Their 25th–75th percentile becomes the allowed range. The model chooses a price inside it and writes a short reason; any answer outside the range is clipped back into it.

The model provider is a setting (`Suggestions:Provider` = `Gemini` or `Ollama`), so the app can switch between a cloud model and a local one without code changes.

## Architecture

A single ASP.NET Core MVC project with a deliberately flat structure:

```
src/Elden.Web
├── Controllers/    thin controllers: bind the model, call a service, return a view
├── Services/       business logic, one service per screen (SearchService, DraftService, SuggestionService …)
│   └── Erp/        invoice building and the ERP dispatch queue
├── Models/         EF Core entities and enums
├── ViewModels/     view models and form models with DataAnnotations validation
├── Data/           DbContext, entity configurations, migrations, seeders
├── Hubs/           SignalR chat hub
├── Helpers/        slugs, geo points, sequential GUIDs, Turkish phone numbers, Result type
└── Views/          Razor views split into partials
tools/Elden.DataImport   console tool that imports listing CSV files into the database
tests/Elden.Web.Tests    xUnit tests
```

Design decisions:

- Controllers call services directly, and services use the `DbContext` directly, with no repository or mediator layer.
- Expected failures (wrong password, e-mail already taken) are returned as a `Result` instead of thrown as exceptions.
- Primary keys are sequential GUIDs to avoid clustered index fragmentation in SQL Server.
- Routes are in Turkish and slug-based: `/ilan/{slug}-{id}`, `/ara`, `/ilan-ver`, `/satici/{username}`.

## Getting Started

Requirements: .NET 9 SDK and a local SQL Server (LocalDB or Developer edition).

```bash
git clone https://github.com/ekindenizpolat/elden-marketplace.git
cd elden-marketplace

# Create the database with Turkish collation, then apply the schema
sqlcmd -S "(localdb)\EldenLocalDb" -E -Q "CREATE DATABASE Elden COLLATE Turkish_100_CI_AS;"
dotnet tool restore
dotnet dotnet-ef database update --project src/Elden.Web

# Optional: Gemini key for AI suggestions (never stored in appsettings.json)
dotnet user-secrets set "Suggestions:Gemini:ApiKey" "<your-key>" --project src/Elden.Web

dotnet run --project src/Elden.Web
```

See [`docs/development.md`](docs/development.md) for the full setup (Turkish collation, data import, local model).

**About the data:** the listing data used during development is not included in this repository. The import tool (`tools/Elden.DataImport`) expects CSV files in `data/`. ERP codes in the configuration are placeholders, and the payment gateway is a mock.

**Known issue:** the image library (SixLabors.ImageSharp 3.1.12) has two published security advisories ([GHSA-wmxv-xphr-5c9g](https://github.com/advisories/GHSA-wmxv-xphr-5c9g), [GHSA-v76p-62qx-wwq2](https://github.com/advisories/GHSA-v76p-62qx-wwq2)). The fixed 4.x release requires a Six Labors license key, so the project stays on 3.1.12 for now and lists these two advisories explicitly in `Directory.Build.props`; any new advisory still fails the build.

## Tests

```bash
dotnet test
```

Unit tests run without a database. Service tests run against a real SQL Server when the `ELDEN_TEST_DB` connection string is set, and are skipped otherwise. GitHub Actions runs both on every push.

## Team

- **Ekin Deniz Polat:** car and computer categories with their filters, car listing flow, admin panel, login screen, search bar, development of the suggestion service
- **[Failk](https://github.com/Failk):** profile pages, initial Gemini integration, two-factor login, cart and payment flow, ERP integration, notification and reporting system
- A business analyst teammate gathered the listing data and defined the ERP requirements.
