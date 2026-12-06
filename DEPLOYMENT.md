# Grivko deployment

The GitHub Actions workflow deploys on every push to `master`. A manual `workflow_dispatch` run is also available and is permitted only when the selected ref is `master`; it uses the same production environment, migration guard, server checks, sync, and Compose command.

## GitHub configuration

Create a GitHub Environment named `production` and configure these exact values there. The workflow fails before transferring files if any item is missing.

| Kind | Name | Purpose |
|---|---|---|
| Environment variable | `DEPLOY_HOST` | SSH host name or IP address |
| Environment variable | `DEPLOY_USER` | SSH account |
| Environment variable | `DEPLOY_PORT` | SSH port, from 1 through 65535 |
| Environment variable | `DEPLOY_PATH` | Existing absolute application directory on the server |
| Environment variable | `COMPOSE_PROJECT_NAME` | Existing Compose project name; must match the deployment whose data volumes are to be retained |
| Environment secret | `SSH_PRIVATE_KEY` | Private key for the deployment SSH account |
| Environment secret | `SSH_KNOWN_HOSTS` | Strictly pinned known_hosts entry or entries for `DEPLOY_HOST` and `DEPLOY_PORT`; obtain and verify fingerprints through a trusted channel before saving |

Do not use `ssh-keyscan` at deployment time. The workflow enforces host key checking against `SSH_KNOWN_HOSTS` and does not fall back to accepting unknown keys.

## Server prerequisites

Before the first run, provision the deployment directory and its server-side `.env` manually. The workflow checks that the directory and `.env` already exist, plus Docker and the Docker Compose plugin, before it starts rsync. It never uploads, reads, prints, replaces, or removes `.env`; keep the production application configuration and credentials in that server-side file. Populate all variables required by the Compose file, including secure production database, JWT, owner/bootstrap, CORS, and integration settings; development fallback values in Compose are not suitable for production.

The configured Compose project must be the one already owning the production containers and named volumes. Confirm this on the server before configuring `COMPOSE_PROJECT_NAME`; a different name can create a separate project and empty volumes. The server must have a TLS reverse proxy configured to reach the API and web service on their loopback-bound host ports. This workflow does not configure DNS or the reverse proxy.

The Compose file binds published API and web ports to `127.0.0.1`. The API is explicitly started with `ASPNETCORE_ENVIRONMENT=Production`.

## Database migrations and volume safety

The workflow compares changed files before sync and stops if a push or manual deployment commit changes anything under `database/migrations/`. Those migrations must be handled separately by the database architect after an explicit task and approval. The API runs as `Production`, where the application’s migration and development seed block is not entered. The workflow does not execute migration commands, `docker compose down`, volume deletion, or prune operations. Its `docker compose up -d --build` invocation preserves existing named volumes; verify that the configured Compose project matches the existing production project before the initial deployment.

## Deployment behavior

Only pushes to `master` trigger automatic deployment. The sync omits `.env` and does not use deletion mode. No productive deployment has been run as part of preparing this workflow.
