# Database migrations

Migrations are forward-only SQL artifacts for deployment and are mirrored by the EF Core model. `0001_foundation.sql` creates the Phase 1 identity and tenancy schema. Once the first EF migration is generated, the SQL artifact and model snapshot must be reviewed together. Production deploys run migrations as a separate, locked job before API rollout.

