# Grivko deployment

The GitHub Actions workflow deploys on every push to `master`. A manual `workflow_dispatch` run is also available and is permitted only when the selected ref is `master`; it uses the same production environment, migration guard, server checks, sync, and Compose command. If the selected commit changes database migrations, the manual run requires the `migrations_already_applied` confirmation described below.

## GitHub configuration

Create a GitHub Environment named `production` and configure these exact values there. The workflow fails before transferring files if any item is missing.

| Kind | Name | Purpose |
|---|---|---|
| Environment variable | `DEPLOY_HOST` | SSH host name or IP address |
| Environment variable | `DEPLOY_USER` | SSH account |
| Environment variable | `DEPLOY_PORT` | SSH port, from 1 through 65535 |
| Environment variable | `DEPLOY_PATH` | Existing absolute application directory on the server |
| Environment variable | `COMPOSE_PROJECT_NAME` | Existing Compose project name; must match the deployment whose data volumes are to be retained |
| Environment secret | `SSH_PRIVATE_KEY` | Private key for the deployment SSH account; it may be passphrase-protected |
| Environment secret | `SSH_KEY_PASSPHRASE` | Passphrase for the encrypted `SSH_PRIVATE_KEY` |

Do not use `ssh-keyscan` at deployment time. The workflow embeds the already verified ED25519 host public key for `[kleverweb.de]:22022` and enforces `StrictHostKeyChecking=yes`; it has no `SSH_KNOWN_HOSTS` secret and does not accept unknown keys. SSH secrets are scoped to the setup step; the private-key file is removed after it is loaded into OpenSSH's agent, and the agent is stopped at job end. A missing or incorrect passphrase for the encrypted key fails with a generic key-loading error; secret values are not logged or written to `GITHUB_ENV`. If the server's host key changes, verify the replacement through a trusted channel and review the pinned key update before deployment.

## Server prerequisites

Grivko has no permanent server-side `.env`; its production runtime values are maintained by the Container Manager. The workflow no longer requires, validates, reads, uploads, creates, or replaces a server `.env`. Deployment is currently blocked before rsync and Compose restart because `docker-compose.yml` resolves values from the environment of the `docker compose` process or a Compose env file; it cannot inherit variables merely from an already running container. Recreating the services without the exact manager-provided configuration could silently replace their runtime values with Compose development defaults, so the workflow fails closed until that configuration source and invocation are confirmed. No secrets are read from container defaults, transferred from GitHub, or written into a temporary env file.

The Compose configuration source must provide the relevant interpolated variables: `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD`, `REDIS_CONNECTION`, `JWT_ISSUER`, `JWT_AUDIENCE`, `JWT_SIGNING_KEY`, `FIRMWARE_STORAGE_PATH`, `TIME_CLOCK_BOOTSTRAP_KEY`, `DATA_PROTECTION_KEY_RING_PATH`, `MOBILE_APP_LATEST_VERSION`, `MOBILE_APP_UPDATE_URL`, `SEED_OWNER_EMAIL`, `SEED_OWNER_PASSWORD`, `CORS_ORIGIN_0`, `AI_GROQ_API_KEY`, `AI_GROQ_BASE_URL`, `AI_GROQ_TRANSCRIPTION_MODEL`, `AI_DEEPSEEK_API_KEY`, `AI_DEEPSEEK_BASE_URL`, `AI_DEEPSEEK_MODEL`, `OCR_BASE_URL`, `API_PORT`, `WEB_PORT`, and `NUXT_PUBLIC_API_BASE`. `ASPNETCORE_ENVIRONMENT=Production` is set by the deployment command once the configuration source is confirmed. Do not rely on the current Compose fallback values for production.

The configured Compose project must be the one already owning the production containers and named volumes. Confirm this on the server before configuring `COMPOSE_PROJECT_NAME`; a different name can create a separate project and empty volumes. The server must have a TLS reverse proxy configured to reach the API and web service on their loopback-bound host ports. This workflow does not configure DNS or the reverse proxy.

The Compose file binds published API and web ports to `127.0.0.1`. The API is explicitly started with `ASPNETCORE_ENVIRONMENT=Production`.

## Database migrations and volume safety

If its configuration-source blocker is resolved, before sync the workflow queries GitHub Actions for all runs of this deploy workflow on `master`, in newest-first order, and uses the `head_sha` of the newest run whose status is completed and conclusion is successful as the last successful Production deployment baseline. It compares the Git trees at `baseline` and the current SHA; thus a later push still detects any migration file left in the deployment diff after an earlier failed deployment. The token is limited to Actions read access, checkout fetches complete Git history, and a missing baseline, unavailable API result, missing baseline commit, or non-ancestor baseline makes an automatic push fail closed. For a recovery after separately approved and applied DBA treatment, `workflow_dispatch` on `master` can proceed without a valid baseline or despite migration changes only when `migrations_already_applied=true` is explicitly selected; this is an operator assertion, not evidence that DBA approval or application occurred. The baseline depends on retained Actions run records; if GitHub cannot return a usable run or its commit is no longer available, automatic deployment remains blocked. This workflow never runs migrations. The API runs as `Production`, where the application's migration and development seed block is not entered. It also never executes `docker compose down`, volume deletion, or prune operations. Its `docker compose up -d --build` invocation preserves existing named volumes; afterward the workflow polls `/api/v1/health` through the published loopback port and fails if the API is not healthy within 60 seconds. This health check makes no database changes. Verify that the configured Compose project matches the existing production project before the initial deployment.

## Deployment behavior

Only pushes to `master` trigger automatic deployment. If the configuration-source blocker is resolved, the sync omits `.env` and does not use deletion mode. No productive deployment has been run as part of preparing this workflow.
