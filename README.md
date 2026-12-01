![Logo](medic-appointment.png)

# Medical Appointment System

A medical appointment platform for **patients** and **doctors**, built as .NET 9 microservices with a Next.js 16 frontend.

- **Patients:** search doctors, book an appointment in a free slot, cancel it, edit their profile, read their medical history and consultation notes, and share medical documents.
- **Doctors:** manage their agenda and weekly hours, block time off, confirm, reschedule, complete and document appointments, keep each patient's medical history, issue documents (prescriptions, orders, certificates…) and see their care statistics.
- **Notifications:** emails for new, confirmed, cancelled and rescheduled appointments.

---

## Architecture

```mermaid
flowchart LR
    Browser -->|"/api/* (same origin)"| Next[Next.js frontend<br/>:3000]
    Next -->|rewrite| GW[API Gateway<br/>YARP · JWT · rate limit<br/>:5216 / :7085]

    GW --> Auth[Auth Service]
    GW --> Doctor[Doctor Service]
    GW --> Patient[Patient Service]
    GW --> Appt[Appointment Service]
    GW --> MR[Medical Record Service]

    Appt -->|HTTP: availability, doctor email| Doctor
    Patient -->|HTTP: doctor ↔ patient relationship| Appt
    MR -->|HTTP: doctor ↔ patient relationship| Appt

    Appt -->|events| MQ[(RabbitMQ<br/>medic_events)]
    MQ --> Notif[Notification Service] --> SMTP[(SMTP)]
    MQ --> MR

    Appt --- Redis[(Redis)]
    Patient --- S3[(AWS S3)]
    Auth & Doctor & Patient & Appt & MR & Notif --- PG[(PostgreSQL<br/>one DB per service)]
```

Every service follows Clean Architecture: `Domain` → `Application` (use cases, DTOs, interfaces) → `Infrastructure` (EF Core, RabbitMQ, Redis, S3, HTTP clients) → `API` (controllers).

### Services

| Service | HTTPS / HTTP port | Responsibility |
|---|---|---|
| API Gateway | 7085 / 5216 | Reverse proxy (YARP), JWT validation, per-IP rate limiting, health checks |
| Auth Service | 7248 / 5093 | Register, login, logout, `me`. Issues the JWT in an httpOnly cookie |
| Doctor Service | 7098 / 5015 | Doctor profiles, weekly hours, time off, availability per date, public directory |
| Patient Service | 7187 / 5197 | Patient profiles and medical documents (S3) |
| Appointment Service | 7283 / 5266 | Booking, confirm, reschedule, cancel, complete, patient list, statistics |
| Medical Record Service | 7280 / 5005 | Consultation records (notes) and medical background |
| Notification Service | 7016 / 5206 | Consumes appointment events and sends emails |

### Security model

- The JWT lives in an **httpOnly, Secure, SameSite=Strict cookie** (`medic_token`); JavaScript never sees it.
- The browser only talks to the Next.js origin; `next.config.ts` proxies `/api/*` to the gateway, so no CORS is needed.
- **JWT signed with RS256:** only the Auth Service holds the RSA private key, so only it can issue tokens. The gateway and the other services hold just the public key: they can validate tokens but never forge one.
- The **gateway validates the JWT** (from the cookie) and copies it into the `Authorization` header for the services. Each service validates it again.
- **Rate limiting per client IP:** 10 req/min on `/api/auth/*`, 100 req/min elsewhere (configurable in `RateLimiting`). With `Redis:ConnectionString` set on the gateway the counters live in Redis, so the limit holds across several gateway instances; without it each instance counts in memory.
- **Ownership checks:** only the patient or doctor of an appointment can read or cancel it; only its doctor can confirm, reschedule, complete it or write its notes. A doctor can see a patient's history, background and documents only if they share a non-cancelled appointment (checked against the Appointment Service, forwarding the doctor's JWT).

### Events (RabbitMQ exchange `medic_events`, topic)

| Routing key | Published when | Consumers |
|---|---|---|
| `appointment.created` | A patient books | Notification (emails patient + doctor) |
| `appointment.confirmed` | The doctor confirms | Notification (emails patient) |
| `appointment.rescheduled` | The doctor moves it | Notification (emails patient) |
| `appointment.cancelled` | Patient or doctor cancels | Notification (emails the other party) |
| `appointment.completed` | The doctor completes it | Medical Record (creates the empty record) |

Events are not lost if RabbitMQ is down: the Appointment Service uses a **transactional outbox**. Each event is saved in the `outbox_messages` table in the same transaction as the appointment change, and a background worker sends pending events to RabbitMQ (persistent messages with publisher confirms). Delivery is at-least-once, so consumers deduplicate: the Notification Service records each processed `MessageId` (`processed_messages`), and the Medical Record Service creates at most one record per appointment.

---

## Getting started

### Prerequisites

- .NET 9 SDK and the EF Core tool (`dotnet tool install -g dotnet-ef`)
- Docker Desktop
- Bun 1.3+ (or Node 20+)
- A trusted HTTPS dev certificate: `dotnet dev-certs https --trust`

### 1. Infrastructure

```bash
cp .env.example .env        # then set the passwords
docker compose up -d        # PostgreSQL, RabbitMQ (UI on :15672), Redis
```

### 2. Service configuration

Each service reads secrets from `appsettings.Development.json`, which is **git-ignored**. Copy the example next to it and fill in the values:

```bash
cp src/AuthService/AuthService.API/appsettings.Development.example.json \
   src/AuthService/AuthService.API/appsettings.Development.json
# repeat for every *.API project and src/ApiGateway
```

| Key | Used by |
|---|---|
| `ConnectionStrings:DefaultConnection` | every service with a database |
| `Jwt:PrivateKey` | **Auth only** — RSA private key (see below) |
| `Jwt:PublicKey` | gateway + Appointment, Doctor, Medical Record, Patient — the matching public key |
| `Jwt:Issuer`, `Jwt:Audience` | gateway + every API (**same values everywhere**) |
| `RabbitMQ:*` | Appointment, Medical Record, Notification |
| `Redis:ConnectionString` | Appointment, gateway (shared rate limiting; optional) |
| `Smtp:*` | Notification (e.g. a Mailtrap sandbox) |
| `AWS:*` | Patient (S3 bucket for documents) |
| `Services:DoctorService` | Appointment |
| `Services:AppointmentService` | Patient, Medical Record |
| `Scheduling:SlotMinutes` | Appointment (default 30) |

#### JWT signing keys (RS256)

Generate one RSA key pair. Both values are base64 DER (one line each, safe to paste into JSON):

```bash
node -e "const {publicKey,privateKey}=require('crypto').generateKeyPairSync('rsa',{modulusLength:2048,publicKeyEncoding:{type:'spki',format:'der'},privateKeyEncoding:{type:'pkcs8',format:'der'}});console.log('Jwt:PrivateKey =',privateKey.toString('base64'));console.log('Jwt:PublicKey  =',publicKey.toString('base64'))"
```

Put `Jwt:PrivateKey` **only** in the Auth Service, and `Jwt:PublicKey` in the gateway and the other APIs. In production pass them as environment variables (`Jwt__PrivateKey`, `Jwt__PublicKey`) from a secret store. Never reuse the development pair, and never commit either key. Rotating the pair signs everyone out (old tokens stop validating).

#### Database migrations

In **Development**, each service migrates its database when it starts. In any other environment it does not, because several replicas starting together would race to migrate the same database. Run migrations once per deploy, before starting the new version:

```bash
# build a self-contained migration bundle per service (in CI)
cd src/AppointmentService
dotnet ef migrations bundle -p AppointmentService.Infrastructure -s AppointmentService.API -o efbundle-appointments

# run it against the target database during the deploy
./efbundle-appointments --connection "<connection string>"
```

(Set `Database:MigrateOnStartup=true` to keep migrating on startup outside Development, e.g. on a single-instance staging server.)

To add a migration:

```bash
cd src/DoctorService
dotnet ef migrations add <Name> -p Doctor.Infrastructure/DoctorService.Infrastructure.csproj -s DoctorService.API/DoctorService.API.csproj
```

(The design-time factories read `DESIGN_TIME_CONNECTION_STRING` if a live connection is ever needed.)

### 3. Run the services

Start each API (and the gateway) with the `https` profile, e.g.:

```bash
dotnet run --project src/ApiGateway --launch-profile https
dotnet run --project src/AuthService/AuthService.API --launch-profile https
# … DoctorService.API, PatientService.API, AppointmentService.API,
#   MedicalRecordService.API, NotificationService.API
```

Check `https://localhost:7085/health` — every service should report `Healthy`.

### 4. Run the frontend

```bash
cd medical-appointment-front
cp .env.example .env.local   # API_GATEWAY_URL=http://localhost:5216
bun install
bun dev                      # http://localhost:3000
```

---

## Main API routes (through the gateway)

| Area | Routes |
|---|---|
| Auth | `POST /api/auth/register/{patient,doctor}`, `POST /api/auth/login`, `POST /api/auth/logout`, `GET /api/auth/me` |
| Public | `GET /api/doctors/public`, `GET /api/doctors/public/specialties`, `GET /api/doctors/public/{userId}` |
| Doctor self | `GET/PUT /api/doctors/me`, `PUT /api/doctors/me/schedules`, `GET/POST/DELETE /api/doctors/me/time-off` |
| Booking | `GET /api/appointments/available-slots?doctorId=&date=`, `POST /api/appointments` |
| Appointment actions | `PUT /api/appointments/{id}/{confirm,reschedule,cancel,complete}` |
| Patient appointments | `GET /api/appointments/my-appointments?scope=upcoming|history`, `GET /api/appointments/my-appointments/counts` |
| Doctor views | `GET /api/appointments/my-schedule?scope=pending|upcoming|past|cancelled&search=`, `GET /api/appointments/my-schedule/{counts,range?from=&to=}`, `GET /api/appointments/{my-patients?search=,my-stats}`, `GET /api/appointments/my-patients/{patientId}/appointments` |
| Patient | `GET/PUT /api/patients/profile`, `GET/POST /api/patients/documents?uploadedBy=Patient|Doctor` |
| Doctor → patient | `GET /api/patients/{patientId}`, `GET/POST /api/patients/{patientId}/documents` |
| Clinical | `GET /api/medical-records/{my-history,my-consultations,my-consultations/pending-count}`, `GET /api/medical-records/patient/{patientId}`, `PUT /api/medical-records/{id}/notes`, `GET /api/medical-records/background/me`, `GET/PUT /api/medical-records/background/{patientId}` |

**Lists are paginated:** `?page=1&pageSize=20` (max 100) returns `{ items, total, page, pageSize }`. Filtering (`scope`, `search`, `uploadedBy`) and ordering happen in the database. Appointment lists also take `today=YYYY-MM-DD` (the browser's date) to split upcoming from past.

Errors always come back as `{ "message": "..." }` with 400 (business rule), 403 (not yours), 404 (not found), 429 (rate limit) or 503 (a service it depends on is unavailable).
