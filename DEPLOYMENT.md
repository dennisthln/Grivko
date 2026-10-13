# Deployment architecture

Run the API as stateless containers behind a TLS reverse proxy. Use managed PostgreSQL with point-in-time recovery, Redis with authentication/TLS, object storage for documents, and a worker deployment for outbox/background jobs. Each environment has separate credentials and storage. Logs, metrics, traces, and audit records are retained according to documented GDPR policies. Backups are encrypted and restoration is rehearsed.

The web app is a Nuxt Node deployment or static-compatible deployment once its API runtime needs are fixed. Flutter releases use signed Android/iOS pipelines. CI runs format, build, unit tests, PostgreSQL integration tests, dependency scanning, and migration validation before deployment.

