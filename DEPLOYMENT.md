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
| Environment secret | `SSH_KEY_PASSPHRASE` | Optional passphrase for `SSH_PRIVATE_KEY`; required when that key is encrypted, left unset for an unencrypted key |
| Environment secret | `SSH_KNOWN_HOSTS` | Strictly pinned known_hosts entry or entries for `DEPLOY_HOST` and `DEPLOY_PORT`; obtain and verify fingerprints through a trusted channel before saving |

Do not use `ssh-keyscan` at deployment time. The workflow enforces `StrictHostKeyChecking=yes` against `SSH_KNOWN_HOSTS` and does not fall back to accepting unknown keys. For a non-default SSH port, the pinned entry must use `[DEPLOY_HOST]:DEPLOY_PORT` followed by the verified host-key type and public key. An error such as `No ED25519 host key is known for [host]:port` means the production `SSH_KNOWN_HOSTS` secret lacks a matching verified ED25519 entry for that exact host and port; update it only from a trusted fingerprint source, and keep strict checking enabled. SSH secrets are scoped to the setup step; the private-key file is removed after it is loaded into OpenSSH's agent, and the agent is stopped at job end. A missing or incorrect passphrase for an encrypted key fails with a generic key-loading error; secret values are not logged or written to `GITHUB_ENV`.

## Server prerequisites

Before the first run, provision the deployment directory and its server-side `.env` manually. The workflow checks that the directory and `.env` already exist, plus Docker, the Docker Compose plugin, and `curl`, before it starts rsync. It validates `POSTGRES_PASSWORD`, `JWT_SIGNING_KEY` (at least 32 characters), `SEED_OWNER_PASSWORD`, and `TIME_CLOCK_BOOTSTRAP_KEY` on the server; empty values and the development placeholders from Compose and `.env.example` stop the run before file transfer. The values are parsed on the server only and are never printed or returned to GitHub Actions. The workflow never uploads, replaces, or removes `.env`; keep the production application configuration and credentials in that server-side file. Populate all variables required by the Compose file, including secure production database, JWT, owner/bootstrap, CORS, and integration settings; development fallback values in Compose are not suitable for production.

The configured Compose project must be the one already owning the production containers and named volumes. Confirm this on the server before configuring `COMPOSE_PROJECT_NAME`; a different name can create a separate project and empty volumes. The server must have a TLS reverse proxy configured to reach the API and web service on their loopback-bound host ports. This workflow does not configure DNS or the reverse proxy.

The Compose file binds published API and web ports to `127.0.0.1`. The API is explicitly started with `ASPNETCORE_ENVIRONMENT=Production`.

## Database migrations and volume safety

Before sync, the workflow queries GitHub Actions for all runs of this deploy workflow on `master`, in newest-first order, and uses the `head_sha` of the newest run whose status is completed and conclusion is successful as the last successful Production deployment baseline. It compares the Git trees at `baseline` and the current SHA; thus a later push still detects any migration file left in the deployment diff after an earlier failed deployment. The token is limited to Actions read access, checkout fetches complete Git history, and a missing baseline, unavailable API result, missing baseline commit, or non-ancestor baseline makes an automatic push fail closed. For a recovery after separately approved and applied DBA treatment, `workflow_dispatch` on `master` can proceed without a valid baseline or despite migration changes only when `migrations_already_applied=true` is explicitly selected; this is an operator assertion, not evidence that DBA approval or application occurred. The baseline depends on retained Actions run records; if GitHub cannot return a usable run or its commit is no longer available, automatic deployment remains blocked. This workflow never runs migrations. The API runs as `Production`, where the application's migration and development seed block is not entered. It also never executes `docker compose down`, volume deletion, or prune operations. Its `docker compose up -d --build` invocation preserves existing named volumes; afterward the workflow polls `/api/v1/health` through the published loopback port and fails if the API is not healthy within 60 seconds. This health check makes no database changes. Verify that the configured Compose project matches the existing production project before the initial deployment.

## Deployment behavior

Only pushes to `master` trigger automatic deployment. The sync omits `.env` and does not use deletion mode. No productive deployment has been run as part of preparing this workflow.
