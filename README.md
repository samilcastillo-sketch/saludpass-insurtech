# SaludPass Insurtech — Plataforma Completa (Fases 1 a 4)

> Proyecto original de portafolio orientado a los estándares técnicos de aseguradoras y entidades financieras (Android + iOS + Backend corporativo). **No está afiliado ni representa a ninguna empresa real.**

## Estado implementado

### Fase 1 — Base, Seguridad y Arquitectura
- **Backend en .NET 8 (C#)** con **Clean Architecture** (`Domain` → `Application` → `Infrastructure` → `Api`).
- **Autenticación segura:** JWT (`15 min`), Refresh Token opaco en **SHA-256** con **rotación + detección de reutilización** (`TOKEN_REUSE_DETECTED`) y contraseñas con **PBKDF2-SHA256** (`100,000` iteraciones).
- **RBAC:** `AFILIADO`, `ANALISTA` y `AUDITOR` (el registro público siempre asigna `AFILIADO`).
- **Protección de PII y trazabilidad:** cédula enmascarada (`001-*******-4`), `X-Correlation-Id`, errores **ProblemDetails (RFC 7807)** y Swagger con `Bearer`.

### Fase 2 — Pólizas, Dependientes y Carnet Digital QR (Offline)
- **Planes, pólizas y dependientes:** catálogo sembrado (`Plan Básico Familiar`, `Plan Royal Salud`, `Plan Global Internacional`), póliza demo `SP-2026-000101` con 2 dependientes.
- **Control contra IDOR / BOLA:** un `AFILIADO` solo puede consultar o modificar sus propias pólizas y su carnet (`403 POLICY_ACCESS_DENIED`).
- **Reglas de negocio y borrado lógico:** límite de dependientes por plan, detección de duplicados, cédula opcional para menores y desactivación lógica auditada (`IsActive = false`, `RemovedAt`).
- **Carnet digital verificable offline:** firmado con **HMAC-SHA256** usando una subclave derivada del secreto maestro (`SP1.{payload}.{signature}`), TTL offline de **72 h**, código corto de verificación (8 hex) y endpoint `/api/v1/cards/verify` que valida firma, expiración y vigencia real de la póliza.
- **App móvil (Android e iOS):** pantallas `PoliciesScreen` y `DigitalCardScreen` con caché cifrada local en `expo-secure-store` (**Keystore / Keychain**) para mostrar el carnet sin conexión.

### Fase 3 — Autorizaciones Médicas, Reembolsos y Adjuntos Privados
- **Máquina de estados finita (`ClaimStateMachine`):** `RECIBIDO → EN_REVISION → OBSERVADO → EN_REVISION → APROBADO / RECHAZADO` (estados finales inmutables, historial completo en `claim_status_history`).
- **Almacenamiento privado intercambiable (`IPrivateFileStorage`):** archivos guardados fuera de `wwwroot` con claves opacas y prevención de *path traversal* (listo para reemplazar por S3 / MinIO).
- **Seguridad de carga:** allowlist (`PDF`, `JPG`, `PNG`), límite `5 MB`, validación real por **magic bytes** (`%PDF`, `FF D8 FF`, `89 50 4E 47`) y checksum **SHA-256**.
- **URLs firmadas estilo S3 Pre-Signed URL:** `download-url` emite tokens HMAC-SHA256 temporales (**5 min**) con subclave derivada separada; la descarga agrega `X-Content-Type-Options: nosniff`.
- **RBAC y anti-IDOR:** solo `ANALISTA` transiciona estados (`AUDITOR` es solo lectura); `AFILIADO` solo ve/adjunta/reenvía sus propias solicitudes (`OBSERVADO → EN_REVISION`).
- **App móvil:** pantalla `ClaimsScreen` con listado, detalle, historial de estados, creación de solicitud y reenvío.

## Arquitectura

```mermaid
flowchart LR
    Mobile["App Móvil (Android / iOS)<br/>React Native + Expo<br/>SecureStore (Keychain / Keystore)"]
    API["SaludPass.Api (.NET 8)<br/>CorrelationId + ProblemDetails<br/>JWT Bearer + RBAC + Swagger"]
    APP["SaludPass.Application<br/>AuthService · DTOs · Contracts"]
    DOM["SaludPass.Domain<br/>User · RefreshToken · AuditLog · Roles"]
    INF["SaludPass.Infrastructure<br/>EF Core · PBKDF2 · JWT"]
    DB[("SQLite (dev) /<br/>PostgreSQL 16 (docker)")]

    Mobile -->|"HTTPS + Bearer + X-Correlation-Id"| API
    API --> APP
    APP --> DOM
    INF -.->|"implementa contratos"| APP
    INF --> DB
```

## Estructura del repositorio

```text
21-saludpass-insurtech/
├── SaludPass.sln
├── docker-compose.yml
├── .env.example
├── src/
│   ├── backend-dotnet/
│   │   ├── Dockerfile
│   │   ├── SaludPass.Domain/          # Entidades, enums y excepciones de dominio
│   │   ├── SaludPass.Application/     # DTOs, contratos y casos de uso (AuthService)
│   │   ├── SaludPass.Infrastructure/  # EF Core, repositorios, PBKDF2, JWT, Seed
│   │   └── SaludPass.Api/             # Controladores, middlewares, Swagger y Program.cs
│   └── mobile-expo/                   # Cliente Android/iOS (TypeScript + SecureStore)
└── tests/
    └── SaludPass.Tests/               # Pruebas unitarias xUnit (Auth, rotación, reuse attack)
```

### Fase 4 — Pagos Idempotentes, Recibo PDF y CI/CD
- **Idempotencia bancaria (`Idempotency-Key`):** `POST /api/v1/payments` devuelve `201 Created` (`X-Idempotent-Replay: false`) en el primer cobro y `200 OK` (`X-Idempotent-Replay: true`) al reintentar con la misma clave y payload. Reutilizar la clave con datos distintos devuelve `409 IDEMPOTENCY_KEY_PAYLOAD_MISMATCH`.
- **Doble protección contra cobros duplicados:** índice único compuesto `(UserId, IdempotencyKey)` y `(PolicyId, PeriodYear, PeriodMonth)` + captura atómica de carrera concurrente (`TrySaveAtomicAsync`).
- **Higiene financiera y PCI-DSS:** el monto se lee siempre del plan en el servidor (nunca del cliente) y solo se aceptan los últimos 4 dígitos (`cardLast4`), jamás PAN ni CVV.
- **Comprobante PDF 1.4 sin dependencias:** `SimpleReceiptPdfGenerator` genera PDFs válidos con tabla `xref` real en `/api/v1/payments/{id}/receipt.pdf` (`X-Content-Type-Options: nosniff`).
- **CI/CD:** pipeline de GitHub Actions en `.github/workflows/ci.yml` (build `Release`, pruebas xUnit y validación TypeScript).
- **App móvil:** pantalla `PaymentsScreen` enviando `Idempotency-Key` por operación y mostrando historial de comprobantes.

## Endpoints (Fases 1 a 4)

| Método | Ruta | Acceso | Descripción |
| :--- | :--- | :--- | :--- |
| `GET` | `/api/v1/health` | Público | Estado de salud de la API |
| `POST` | `/api/v1/auth/register` | Público | Registro como `AFILIADO` |
| `POST` | `/api/v1/auth/login` | Público | Emite Access Token + Refresh Token |
| `POST` | `/api/v1/auth/refresh` | Público | Rota Refresh Token y detecta reutilización |
| `POST` | `/api/v1/auth/logout` | Público | Revoca Refresh Token (idempotente) |
| `GET` | `/api/v1/auth/me` | Autenticado | Perfil actual con cédula enmascarada |
| `GET` | `/api/v1/policies/my` | Autenticado | Lista las pólizas propias del usuario |
| `GET` | `/api/v1/policies/{id}` | Dueño / Staff | Detalle de póliza, plan y dependientes (anti-IDOR) |
| `POST` | `/api/v1/policies/{id}/dependents` | Dueño / `ANALISTA` | Agrega dependiente validando límite del plan |
| `DELETE` | `/api/v1/policies/{id}/dependents/{depId}` | Dueño / `ANALISTA` | Baja lógica auditable de dependiente |
| `GET` | `/api/v1/policies/{id}/digital-card` | Dueño / Staff | Emite carnet digital QR firmado con HMAC-SHA256 (72h) |
| `POST` | `/api/v1/cards/verify` | `ANALISTA`, `AUDITOR` | Verifica firma HMAC, expiración y vigencia de póliza |
| `POST` | `/api/v1/claims` | Dueño / `ANALISTA` | Abre autorización médica o reembolso (`RECIBIDO`) |
| `GET` | `/api/v1/claims/my` | Autenticado | Lista solicitudes propias |
| `GET` | `/api/v1/claims/{id}` | Dueño / Staff | Detalle, adjuntos e historial inmutable |
| `POST` | `/api/v1/claims/{id}/attachments` | Dueño / `ANALISTA` | Sube PDF/JPG/PNG (máx 5MB, *magic bytes*, SHA-256) |
| `GET` | `/api/v1/claims/{id}/attachments/{attId}/download-url` | Dueño / Staff | Emite URL firmada temporal (5 min) |
| `GET` | `/api/v1/claims/attachments/download?token=...` | Token firmado | Descarga privada verificando HMAC y expiración |
| `POST` | `/api/v1/claims/{id}/resubmit` | Dueño / `ANALISTA` | Reenvía solicitud `OBSERVADO → EN_REVISION` |
| `POST` | `/api/v1/claims/{id}/transition` | `ANALISTA` | Avanza estado según `ClaimStateMachine` |
| `POST` | `/api/v1/payments` | Dueño / `ANALISTA` | Pago idempotente de prima (`Idempotency-Key`) |
| `GET` | `/api/v1/payments/my` | Autenticado | Historial de pagos propios |
| `GET` | `/api/v1/payments/{id}` | Dueño / Staff | Detalle de comprobante (anti-IDOR) |
| `GET` | `/api/v1/payments/{id}/receipt.pdf` | Dueño / Staff | Descarga recibo oficial en PDF 1.4 |
| `GET` | `/api/v1/backoffice/overview` | `ANALISTA`, `AUDITOR` | Métricas operativas (usuarios, pólizas, dependientes) |
| `GET` | `/api/v1/backoffice/policies` | `ANALISTA`, `AUDITOR` | Listado global de pólizas |
| `GET` | `/api/v1/backoffice/claims` | `ANALISTA`, `AUDITOR` | Listado global de solicitudes (filtro `?status=`) |
| `GET` | `/api/v1/backoffice/payments` | `ANALISTA`, `AUDITOR` | Listado global de pagos |
| `GET` | `/api/v1/backoffice/users` | `ANALISTA`, `AUDITOR` | Usuarios con PII enmascarada |
| `GET` | `/api/v1/backoffice/audit-logs` | `AUDITOR` | Bitácora de auditoría |

## Cuentas demo (solo en `Development`)

| Rol | Correo | Contraseña |
| :--- | :--- | :--- |
| `AFILIADO` | `afiliado@saludpass.do` | `SaludPass123!` |
| `ANALISTA` | `analista@saludpass.do` | `Analista123!` |
| `AUDITOR` | `auditor@saludpass.do` | `Auditor123!` |

## Cómo ejecutar en local (Linux)

### 1. Backend (.NET 8) y pruebas

```bash
export PATH="$HOME/.dotnet:$PATH"
dotnet test SaludPass.sln
dotnet run --project src/backend-dotnet/SaludPass.Api --urls http://localhost:5080
```

Swagger UI disponible en: `http://localhost:5080/swagger`

### 2. Con Docker y PostgreSQL 16

```bash
cp .env.example .env
docker compose up --build
```

### 3. App móvil (Android & iOS con Expo)

```bash
cd src/mobile-expo
npm install
EXPO_PUBLIC_API_URL=http://TU_IP_LOCAL:5080/api/v1 npx expo start
```

> **Compilar iOS desde Linux:** usa Expo EAS Build (`npx eas build --platform ios --profile preview`) con la configuración ya incluida en `eas.json`.

## Puntos clave para entrevistas técnicas (Banca y Seguros)

- **Arquitectura:** Clean Architecture desacoplada en 4 proyectos (`Domain`, `Application`, `Infrastructure`, `Api`), fácil de portar a PostgreSQL y S3/MinIO sin tocar lógica de negocio.
- **Autenticación y sesión:** JWT corto + Refresh Token opaco hasheado (SHA-256) + rotación + detección de reutilización con revocación de familia completa.
- **Autorización:** RBAC (`AFILIADO`, `ANALISTA`, `AUDITOR`) y protección anti-IDOR/BOLA en pólizas, carnets, reclamos, adjuntos y pagos.
- **Integridad criptográfica:** carnet digital offline y URLs privadas de descarga firmadas con HMAC-SHA256 usando subclaves derivadas separadas por dominio.
- **Seguridad financiera y de archivos:** `Idempotency-Key` con *fingerprint* SHA-256, monto autoritativo del servidor, PCI-safe (`cardLast4`), *magic bytes* en subida de archivos y recibo PDF 1.4 generado en servidor.
