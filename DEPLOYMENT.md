# Grivko deployment

GitHub Actions deploys on every push to `master`. A manual `workflow_dispatch` run is also allowed only when the selected ref is `master`; it uses the `production` Environment, migration guard, server checks, sync, and Compose command. If the selected commit changes database migrations, the operator must confirm with `migrations_already_applied` that the Database Architect reviewed the release migration set and verified in the production migration ledger that all migrations included in this run are already applied.

## GitHub configuration

Create a GitHub Environment named `production` and configure the required items below. The workflow validates required values before rsync; empty values and listed development placeholders fail closed. `POSTGRES_PASSWORD` must be non-empty; the workflow accepts its value without a placeholder comparison. `MOBILE_APP_LATEST_VERSION` is optional. Runtime values come directly from this Environment. The workflow does not check for a server-side `.env` file or validate its contents, and does not read, upload, create, or require one or a temporary environment file.

### Environment variables (non-secret)

| Name | Purpose |
|---|---|
| `DEPLOY_HOST` | SSH host name or IP address; must be `kleverweb.de` for the pinned key |
| `DEPLOY_USER` | SSH account |
| `DEPLOY_PORT` | SSH port; must be `22022` for the pinned key |
| `DEPLOY_PATH` | Existing absolute application directory on the server |
| `COMPOSE_PROJECT_NAME` | Existing Compose project name; must match the production project whose volumes are retained |
| `POSTGRES_DB` | Database name from the existing `ConnectionStrings__Database` |
| `POSTGRES_USER` | Database username from the existing `ConnectionStrings__Database` |
| `REDIS_CONNECTION` | Redis connection string from the existing `ConnectionStrings__Redis` (the current `redis:6379` value is not secret) |
| `JWT_ISSUER` | JWT issuer from the existing production container configuration |
| `JWT_AUDIENCE` | JWT audience from the existing production container configuration |
| `FIRMWARE_STORAGE_PATH` | API container firmware storage path |
| `DATA_PROTECTION_KEY_RING_PATH` | API container data protection key-ring path |
| `MOBILE_APP_LATEST_VERSION` | Optional latest mobile app version advertised by the API; when unset or empty, Compose uses `0.1.0` |
| `MOBILE_APP_UPDATE_URL` | Mobile app update URL |
| `SEED_OWNER_EMAIL` | Owner email from the existing production container configuration; any non-empty value is accepted |
| `CORS_ORIGIN_0` | Allowed web application origin |
| `AI_GROQ_BASE_URL` | Groq API base URL |
| `AI_GROQ_TRANSCRIPTION_MODEL` | Groq transcription model |
| `AI_DEEPSEEK_BASE_URL` | DeepSeek API base URL |
| `AI_DEEPSEEK_MODEL` | DeepSeek model |
| `OCR_BASE_URL` | OCR service base URL |

### Environment secrets

| Name | Purpose |
|---|---|
| `POSTGRES_PASSWORD` | Database password; required and non-empty |
| `JWT_SIGNING_KEY` | JWT signing key; at least 32 characters and not `replace-with-at-least-32-random-characters` |
| `TIME_CLOCK_BOOTSTRAP_KEY` | Time-clock bootstrap key; not `change-me-timeclock-bootstrap-key` |
| `SEED_OWNER_PASSWORD` | Owner password; not `change-me-owner-password` |
| `AI_GROQ_API_KEY` | Groq API key (required and non-empty) |
| `AI_DEEPSEEK_API_KEY` | DeepSeek API key (required and non-empty) |
| `SSH_PRIVATE_KEY` | SSH private key; it may be passphrase-protected |
| `SSH_KEY_PASSPHRASE` | Passphrase for `SSH_PRIVATE_KEY`; may be empty for an unencrypted key |

The workflow embeds the verified ED25519 host public key for `[kleverweb.de]:22022` and enforces `StrictHostKeyChecking=yes`; it does not run `ssh-keyscan`, accept unknown keys, or use an `SSH_KNOWN_HOSTS` secret. SSH secrets are scoped only to the setup step; the private-key file is removed after loading it into OpenSSH's agent, and the agent is stopped at job end. A missing or incorrect passphrase for an encrypted key fails with a generic key-loading error; secret values are not logged or written to `GITHUB_ENV`. If the server's host key changes, verify the replacement through a trusted channel and review the pinned key before deployment.

Application configuration is scoped only to the validation and deploy steps. The deploy step serializes it in process memory, encodes it, and sends it to the remote Compose shell over SSH standard input. Values are not placed in command-line arguments, logs, Actions outputs, persistent files, or `GITHUB_ENV`. The Compose process receives `ASPNETCORE_ENVIRONMENT=Production`. Configure both AI API key secrets even if an integration is not currently used; all required configured values are checked for emptiness before rsync. `MOBILE_APP_LATEST_VERSION` is passed through when configured; if unset or empty, `docker-compose.yml` uses the `0.1.0` fallback. Every Compose invocation uses `--env-file /dev/null`, so Compose cannot implicitly load a server-side `.env`; GitHub-provided process environment is the source for configured values. Compose fallback values remain in use for `MOBILE_APP_LATEST_VERSION`, `API_PORT`, `WEB_PORT`, and `NUXT_PUBLIC_API_BASE` unless those values are explicitly overridden.

## Mapping existing container settings

The production values previously configured on the `mywerkstatt-api-1` container are the source for matching GitHub Environment configuration. For example, take `POSTGRES_DB` and `POSTGRES_USER` from the `Database` and `Username` components of `ConnectionStrings__Database`; put its `Password` component in the `POSTGRES_PASSWORD` secret without copying the value into code or documentation. Map `ConnectionStrings__Redis` to `REDIS_CONNECTION`; keep it a variable while it is the existing credential-free `redis:6379` value, and make it a secret if credentials are added. Map the existing `Jwt__Issuer`, `Jwt__Audience`, `Jwt__SigningKey`, `Firmware__StoragePath`, `TimeClock__BootstrapKey`, `DataProtection__KeyRingPath`, `MobileApp__LatestVersion`, `MobileApp__UpdateUrl`, `Seed__OwnerEmail`, `Seed__OwnerPassword`, `Cors__Origins__0`, `AI__Groq__*`, `AI__DeepSeek__*`, and `OCR__BaseUrl` values to the Compose names shown above; signing keys, passwords, bootstrap keys, and API keys belong in GitHub Secrets. The workflow does not query the Container Manager or import its values automatically, so configure the corresponding GitHub Environment entries from the existing settings.

`API_PORT` is already `49231` in the Compose default, matching the existing API mapping. `WEB_PORT` defaults to `49230`, and `NUXT_PUBLIC_API_BASE` defaults to `https://werkstatt-api.kleverweb.de/api/v1`; these three values do not need GitHub entries unless production needs an override. The workflow supplies `ASPNETCORE_ENVIRONMENT=Production` directly.

## Server prerequisites

The deployment directory must already exist and have Docker Compose and `curl` available. `COMPOSE_PROJECT_NAME` must identify the project already owning production containers and named volumes; another name can create separate containers and empty volumes. The server needs a TLS reverse proxy configured to reach the API and web service on their loopback-bound host ports. This workflow does not configure DNS or the reverse proxy.

The Compose file binds published API and web ports to `127.0.0.1`. The API runs with `ASPNETCORE_ENVIRONMENT=Production`.

## Database migrations and volume safety

Before sync the workflow queries GitHub Actions for all runs of this deploy workflow on `master`, newest first, and uses the `head_sha` of the newest completed successful run as the last successful Production deployment baseline. It compares the Git trees at `baseline` and the current SHA, so a later push still detects migration files left in the deployment diff after an earlier failed deployment. The token is limited to Actions read access, checkout fetches complete Git history, and a missing baseline, unavailable API result, missing baseline commit, or non-ancestor baseline makes an automatic push fail closed. A manual `workflow_dispatch` on `master` can proceed without a valid baseline or despite migration changes only when `migrations_already_applied=true` is explicitly selected. This is an operator assertion that the Database Architect reviewed the release migration set and verified in the production migration ledger that all migrations included in this run are already applied; it does not claim the Database Architect applied them in this task. This workflow does not execute migrations. The baseline depends on retained Actions run records; if GitHub cannot return a usable run or its commit is unavailable, automatic deployment remains blocked. The API runs as `Production`, where the application's migration and development seed block is not entered. It never executes `docker compose down`, volume deletion, or prune operations. `docker compose up -d --build` preserves named volumes; afterward the workflow polls `/api/v1/health` through the published loopback port and fails if the API is not healthy within 60 seconds. This health check makes no database changes. Verify the Compose project before the initial deployment.

## Deployment behavior

Only pushes to `master` trigger automatic deployment. Sync omits `.env` and does not use deletion mode. No productive deployment has been run as part of preparing this workflow.
