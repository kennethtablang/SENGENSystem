# SEN-GEN

SEN-GEN is the enrollment and class scheduling system of STI College Alaminos. It takes students from
registration to subject enlistment online, and builds class schedules with no room, faculty or section
conflicts. It also covers on-the-job training (OJT) monitoring and end-of-term student clearance.

Tuition payment is outside the system and stays with the Cashier's office.

## What it does

| Area | Functions |
|---|---|
| **Enrollment** | Online Student Information Sheet (SIS), document requirements checklist, term activation, student numbers, transferee evaluation, academic records |
| **Enlistment** | Seat requests with live slot counts, conflict and prerequisite checks, Registrar approval |
| **Scheduling** | Constraint-based schedule generator, drag-and-drop board with live conflict checks, overrides, faculty load, publishing |
| **Academic setup** | School years, semesters, buildings and rooms, class sections, subjects and curricula |
| **OJT monitoring** | Required hours per program, the school's own papers filled in (resume, parent consent form, endorsement letter, MOA), an agency's own terms and signed MOA in place of the school's, agency details, time in/out with a daily limit, a weekly duty schedule checked against classes, night shifts, undo and corrections with a kept history, reminders, daily attendance, daily journal, automatic photo compression, review, completion, transfer to a new agency |
| **Student clearance** | Clearance requests, a signing queue for each office, deficiencies (with Excel import), automatic photo compression for proofs, deadline reminders, a block on enrolling next term until it is finished (with an Academic Head override), and a certificate anyone can verify by QR code |
| **File backups** | Finished OJT and clearance files gathered daily, weekly or monthly into a ZIP with named folders. They are removed from the system only after it is downloaded |
| **Student app** | An Android app for students only, with automatic updates, camera photos for the OJT journal and saved PDFs. Students download it at `/get-app` |
| **Administration** | Reports (PDF and Excel), user management, role access, system parameters, email outbox, audit trail, bug reports, ISO/IEC 25010 rating survey |

## Roles

| Role | Main work |
|---|---|
| Student | SIS, enlistment, schedule, My OJT (only while enrolled in an OJT subject), My clearance |
| Faculty Member | Teaching schedule; OJT monitoring for a program when the Academic Head makes them its OJT Coordinator |
| Admission Officer | Document requirements, term activations, student numbers, transferee evaluation |
| Registrar | Registrations, enlistment approvals, academic records, schedule publishing |
| Academic Head | Scheduling, faculty load, curricula, OJT monitoring, clearance requests, file backups |
| Cashier | First clearance signatory |
| School Admin | Every staff function except the Super Admin's; final clearance approval |
| Super Admin | Everything, including user management and the rating survey |

Clearance signatories are set per office on **Clearance setup**, not fixed to a role.

These are the defaults. The School Admin and the Super Admin can turn functions on or off for each role on **Role access**.

## Built with

- **Server:** ASP.NET Core on .NET 10, Entity Framework Core, SQL Server, SignalR, QuestPDF, ClosedXML
- **Client:** React 19, React Router, Vite
- **Student app:** .NET for Android (Android 10 or newer)
- **Tests:** unit tests, and integration tests that run against a real SQL Server database

## Run it on your computer

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download), Node.js 20.19+ or 22.12+, and SQL Server
LocalDB (installed with Visual Studio).

1. Install the client packages:

   ```powershell
   cd sengensystem.client
   npm install
   ```

2. Start the server. It also starts the Vite dev server:

   ```powershell
   cd ..\SENGENSystem.Server
   dotnet run --launch-profile https
   ```

   In Visual Studio, set `SENGENSystem.Server` as the startup project and press **F5**.

3. Open <https://localhost:51683>.

The first start creates the `SENGEN` database, applies all migrations and adds sample data. The API
documentation is at <https://localhost:7166/swagger> (development only).

### Development accounts

| Role | Email |
|---|---|
| Super Admin | `superadmin@stialaminos.local` |
| School Admin | `admin@stialaminos.local` |
| Academic Head | `academichead@stialaminos.local` |
| Registrar | `registrar@stialaminos.local` |
| Admission Officer | `admissionofficer@stialaminos.local` |
| Cashier | `cashier@stialaminos.local` |

The School Admin's password is `Seed:AdminPassword` in `appsettings.Development.json`. The other staff
passwords are in `Common/Persistence/DbInitializer.cs`. The Super Admin must choose a new password at the first
sign-in. The sample staff accounts are created only when `Seed:DemoData` is on, which it never should be on a
live site.

### Settings and secrets

Keep secrets out of the repository. For development, use .NET user secrets:

```powershell
cd SENGENSystem.Server
dotnet user-secrets set "Email:User" "your-address@gmail.com"
dotnet user-secrets set "Email:Password" "your-gmail-app-password"
```

| Setting | Purpose |
|---|---|
| `ConnectionStrings:DefaultConnection` | The SQL Server database (LocalDB by default) |
| `Jwt:Key` | Signs sign-in tokens. A live site needs its own, 32+ characters |
| `Email:User`, `Email:Password` | Gmail account that sends mail. Without them, no email is sent |
| `Email:ClientBaseUrl` | The site address used in emailed links |
| `Files:EncryptionKey` | Encrypts uploaded medical certificates. Needed on a live site |
| `StudentApp:ReleasesFolder` | Where the student app's releases are. Leave it out to use `app-releases` |

Once email is set up, the development server sends **real** messages to the addresses in its database.

## Test

```powershell
dotnet test SENGENSystem.Server.Tests -p:BuildClient=false
cd sengensystem.client
npm run lint
npm run build
```

The integration tests create their own temporary database and do not touch `SENGEN`. Stop the running server
first, because it locks the build output. GitHub Actions runs the same checks (`.github/workflows/ci.yml`).

## Project layout

```text
SENGENSystem.Server/          API
  Domain/                     Entities and enums
  Features/<Name>/            One folder per function: endpoints, rules, documents
  Common/                     Shared parts: sign-in, database and migrations, email, files, audit
SENGENSystem.Server.Tests/    Unit and integration tests
sengensystem.client/          React client
  src/features/<name>/        Pages, matching the server's features
  src/assets/                 Requirements, function list and other project documents
student-app/                  Android app for students, and the script that makes a release
app-releases/                 The app's releases, served to students and to installed apps
deploy/                       Deployment guide and scripts
```

After changing an entity, add a migration. The server applies it at the next start:

```powershell
dotnet ef migrations add <Name> --project SENGENSystem.Server --output-dir Common/Persistence/Migrations
```

## Versions

The number is in `sengensystem.client/package.json`, and everything else reads it from there. What changed is
in [CHANGELOG.md](CHANGELOG.md), which the app also shows under **Help & about > What's new**. To make a new
version, run `.\deploy\new-version.ps1 patch` (or `minor`, or `major`). To see what a server runs, open
`/api/version`.

## More documentation

- [Functions list](sengensystem.client/src/assets/Functions.md)
- [Requirements](sengensystem.client/src/assets/RequirementsSpecifications.md)
- [OJT and clearance requirements](sengensystem.client/src/assets/SENGEN-OJT-and-Clearance-Requirements.md) and
  [progress checklist](sengensystem.client/src/assets/SENGEN-OJT-and-Clearance-Checklist.md),
  [test cases](sengensystem.client/src/assets/SENGEN-OJT-and-Clearance-Test-Cases.md)
- [Student app](student-app/README.md) and [making an app release](app-releases/README.md)
- [Deploying to SmarterASP.NET](deploy/README.md), [deployment plan](deploy/deploymentplan.md) and
  [maintenance plan](deploy/maintenanceplan.md)
