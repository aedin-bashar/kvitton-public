# Kvitton

**Turn receipt photos into a searchable spending history.** Capture a receipt on your phone, check what the reader found, and explore purchases by month, category or shop. Kvitton supports Swedish and English.

This is a demo project for people who want to look at the code or try it out. Please use made-up receipts.

![Kvitton home page with spending this month, categories and recent receipts](docs/images/home.png)

[Screenshots](#screenshots) · [Try the sample](#try-a-receipt) · [Local setup](#run-locally) · [DocumentAI](https://github.com/aedin-bashar/DocumentAI-public) · [Dependency licenses](THIRD-PARTY.md)

| Layer | Technology |
| --- | --- |
| Browser | Angular 22 PWA, TypeScript, Tailwind CSS, ECharts, Leaflet |
| API and worker | ASP.NET Core 10, EF Core, SQL Server |
| Extraction | Built-in sample data, or the separate DocumentAI service with local GLM-OCR and deterministic receipt parsing |
| Reports | CSV, Excel, PDF and an archive of original images |

## Screenshots

![Receipt list, one receipt with its items, spending per month and categories on a phone](docs/images/phone.png)

Every shop, address and purchase in the pictures is made up. DocumentAI read the receipt images with GLM-OCR, and the categories were set afterwards.

## From photo to report

```mermaid
flowchart LR
  UI["Angular PWA"] -->|Upload| API["Kvitton API"]
  API -->|Save and queue| DB[("SQL Server")]
  DB -->|Pending receipt| W["Background worker"]
  W -->|Image via HTTP| OCR["DocumentAI"]
  OCR -->|Fields and warnings| W
  W -->|Save reading| DB
  DB -->|User-scoped queries| API
  API -->|History, maps and reports| UI
```

The diagram shows DocumentAI mode. The browser sends the receipt only to Kvitton. The worker calls the configured analyzer through `IReceiptAnalyzer`. The development default is **Fake**, which returns sample data without reading the uploaded image. You can try the interface without Python, Azure or an OCR account.

- See a notice when the reading looks doubtful, for example when the items do not add up to the total.
- Queue uploads offline and send them when connectivity returns.
- Search receipts and items, edit readings and track warranties and return dates.
- Explore categories, VAT and shop locations from the dedicated Map destination on desktop and mobile. The map uses OpenStreetMap tiles. Address geocoding is disabled in this demo configuration.
- Export a PDF for all eligible purchases or select a date range. Excel and CSV retain receipt IDs for matching items. Text in CSV files cannot run as a spreadsheet formula.

## Run locally

Use .NET SDK 10, SQL Server, Node.js 24 and npm. The PowerShell commands below assume Windows integrated authentication and a local default SQL Server instance. Run from the repository root. The database is **KvittonPublicDemo**. To use another development server, set the environment variable `ConnectionStrings__Kvitton` in the same terminal for both EF and the API. The EF design-time factory reads environment variables and does not read the API user secrets.

```powershell
dotnet tool restore
dotnet restore Kvitton.sln
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$key = New-Object byte[] 48
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$rng.GetBytes($key)
$rng.Dispose()
dotnet user-secrets --project backend/src/Kvitton.Api set "Jwt:SigningKey" ([Convert]::ToBase64String($key))
dotnet ef database update --project backend/src/Kvitton.Infrastructure --startup-project backend/src/Kvitton.Api
dotnet run --project backend/src/Kvitton.Api --launch-profile http
```

The API checks migrations at startup. Run the database update command after schema changes. The development mail provider writes verification links to the API console. Keep those logs private.

In a second terminal, start the browser application.

```powershell
cd frontend
npm ci
npm start
```

Open [localhost:4200](http://localhost:4200), register a test account and follow the verification link in the API console. The development proxy forwards `/api` to port 5033.

## Try a receipt

1. Start [DocumentAI locally](https://github.com/aedin-bashar/DocumentAI-public#run-locally) on port 8000.
2. Stop the Kvitton API and restart it from the repository root with the following session settings.

```powershell
$env:ReceiptAnalysis__Provider = 'DocumentAI'
$env:DocumentAI__BaseUrl = 'http://127.0.0.1:8000'
$env:DocumentAI__TimeoutSeconds = '300'
dotnet run --project backend/src/Kvitton.Api --launch-profile http
```

3. Upload [the synthetic receipt](backend/tests/Kvitton.Infrastructure.Tests/Imaging/Fixtures/sample-01.jpg). Look for **Testboden AB** and **60.00 SEK**. Check the date (1 March 2025) and correct any missing or inaccurate fields in the receipt view. Select March 2025 or all time in reports. Receipt processing can take several minutes on a CPU. Kvitton polls while analysis is pending and updates the result when it finishes. You can manually reanalyse a saved receipt using its original image.

Use a new PowerShell session to return to the sample provider. Keep the local OCR service bound to loopback. A remote service needs HTTPS and access controls.

## Checks

```powershell
dotnet test Kvitton.sln -c Release
cd frontend
npm test -- --watch=false
npm run build
```

For database tests, point `KVITTON_TEST_SQLSERVER` at a dedicated test instance that allows creating and dropping temporary databases. Example for a local Windows instance:

```powershell
$env:KVITTON_TEST_SQLSERVER = 'Server=.;Trusted_Connection=True;TrustServerCertificate=True'
```

To test actual extraction with the local service running, run from the root in a fresh terminal.

```powershell
$env:KVITTON_DOCUMENTAI_SMOKE = '1'
dotnet test backend/tests/Kvitton.Infrastructure.Tests -c Release --filter Category=DocumentAISmoke
```

The legacy Azure adapter is optional. Its live test is disabled by default. Local development uses synthetic test fixtures. Keep real receipts, personal exports, credentials and production configuration outside the repository.

## Source layout

| Directory | Responsibility |
| --- | --- |
| [Domain](backend/src/Kvitton.Domain) | Receipt states, monetary values and business rules |
| [Application](backend/src/Kvitton.Application) | Commands, queries, analysis interfaces and report writers |
| [Infrastructure](backend/src/Kvitton.Infrastructure) | SQL persistence, external adapters and background processing |
| [API](backend/src/Kvitton.Api) | Authentication, endpoints and dependency wiring |
| [Frontend](frontend/src/app) | Capture, review, insights, exports and account management |
| [Tests](backend/tests) | Domain, application, architecture, infrastructure and API checks |

## License

The project's original code is provided under the [MIT license](LICENSE). See [third-party terms](THIRD-PARTY.md), especially QuestPDF, before using or distributing the application.
