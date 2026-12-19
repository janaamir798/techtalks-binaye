# Binaye

Binaye helps the treasurer of an apartment building split monthly expenses fairly and keep an exact record of who paid what. Residents log in and see what their apartment owes, and why.

Built by Jana Alamir for the TechTalks internship with ASP.NET Core (.NET 8), EF Core 8, SQL Server and React. The product and technical documents are in [docs](docs).

## Live site

**URL:** https://binaye-jana.azurewebsites.net

### Demo accounts

All data is synthetic. The password for every account is `Demo2026`.

| Email | Role | What you see |
|---|---|---|
| `treasurer@binaye.demo` | Treasurer | The whole building |
| `resident.a@binaye.demo` | Resident of apartment A | Owes $13.34, with a partial payment and a correction |
| `resident.b@binaye.demo` | Resident of apartment B | Owes $33.33 |

The demo building has a paid October, a November with one partial payment and one reversed expense, and an open December that is ready for "Generate dues".

Refreshing the page logs you out. The login token is kept only in memory, for security.

## Try the full monthly cycle

This is the acceptance test of the PRD (section 6). Start with a new building, so the numbers match exactly.

1. Choose **Register your building**. Add apartments A, B and C with 1 share unit each. Each shows 33.33%.
2. Choose **Invite resident** for A, copy the link, open it in a private window and create the resident's account.
3. In **Expenses**, go to November 2026. Add a $100.00 cleaning expense and a $10.00 repairs expense, both dated in November 2026.
4. In **Monthly dues**, generate November. A is charged $36.68, B $36.66 and C $36.66. Generating again is refused.
5. On the **Dashboard**, open apartment A and record a $20.00 payment. A now owes $16.68.
6. In **Expenses**, reverse the $10.00 expense with the reason "Entered by mistake". A owes $13.34, B $33.33 and C $33.33.
7. As resident A, open the statement. It shows both charges, the payment, the $3.34 correction and a balance of $13.34. Resident A cannot open another apartment or record a payment.

## Run it on your computer

You need Windows with [.NET SDK 8 or later](https://dotnet.microsoft.com/download), [Node.js 20.19 or later](https://nodejs.org) and SQL Server LocalDB (included with Visual Studio and SQL Server Express). All commands are for PowerShell.

**1. Set up (once).** This creates a random key for signing logins, then the database with the demo data:

```powershell
cd backend
$bytes = New-Object byte[] 64
[Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
dotnet user-secrets set "Jwt:SigningKey" ([Convert]::ToBase64String($bytes)) --project Binaye.Api
dotnet run --project Binaye.Api -- seed
```

**2. Start the API** (Swagger is at http://localhost:5247/swagger):

```powershell
dotnet run --project Binaye.Api --launch-profile http
```

**3. Start the React app** in a second PowerShell window, from the repository folder:

```powershell
cd frontend
npm install
npm run dev
```

Open http://localhost:5173 and log in with a demo account.

## Run the tests

```powershell
cd backend
dotnet test
```

The tests create their own temporary LocalDB databases and delete them afterwards. If the build says a file is in use, stop the running API first.

## How it works

- **Money is stored in whole cents.** Each expense is split with the largest-remainder method, so the parts always add up to the exact amount (`Services/ShareSplitter.cs`).
- **The ledger is append-only.** Charges, payments and corrections are only ever added. An apartment's balance is the sum of its entries, and a mistake is fixed with an opposite entry and a reason (`Services/LedgerService.cs`).
- **Payments cover the oldest month first.** This is calculated from the ledger each time a statement is opened (`Services/PaymentAllocator.cs`).
- **Buildings are isolated.** The building comes from the login token, and every query is filtered by it (`Data/BinayeDbContext.cs`). Residents can open only their own statement.

| Folder | Content |
|---|---|
| `backend/Binaye.Api` | The API: `Controllers` (addresses), `Services` (rules), `Data` (database), `Domain` (tables) |
| `backend/Binaye.Tests` | Unit and integration tests |
| `frontend/src` | The React app: `pages`, shared `components.jsx`, `api.js` (calls to the API) |
| `docs` | Proposal, PRD, TDD, diagrams, and the Excel check of a 16-apartment month |

## Known limitations

- **.NET 8 is out of support.** Microsoft stopped updating it in November 2026. The project started on .NET 8 because it was the version installed for the internship. The plan is to upgrade to .NET 10 (LTS) right after the MVP: change the target framework, update the EF Core and ASP.NET Core packages to version 10, run the tests, then change the runtime in Azure.
- **The live database is limited to 32 MB.** It uses the free Azure SQL edition, which is enough for an evaluation but not for a building's real data over the years. Receipt photos do not count, because they are stored as files on the website's disk. Real use would need a paid database size.

## Deploy to Azure

The API serves the React app, so there is one site. `deploy.ps1` builds both and uploads them. Run `az login` only once; after that, `deploy.ps1` alone is enough:

```powershell
az login
.\deploy.ps1
```

The App Service needs these settings:

| Setting | Value |
|---|---|
| `ConnectionStrings__DefaultConnection` | Azure SQL connection string, with `Connect Timeout=120` |
| `Jwt__SigningKey` | A new random key, at least 32 characters long |
| `Frontend__BaseUrl` | The public address of the site, used in invitation links |
| `Storage__ReceiptsPath` | `/home/data/receipts` |
| `Cors__AllowedOrigin` | The public address of the site |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED` | `true` |

To prepare the live database, allow your IP address in the Azure SQL firewall, then run this from `backend`. It is safe to run twice:

```powershell
$env:ConnectionStrings__DefaultConnection = "<Azure SQL connection string>"
dotnet run --project Binaye.Api -- seed
Remove-Item Env:ConnectionStrings__DefaultConnection
```
