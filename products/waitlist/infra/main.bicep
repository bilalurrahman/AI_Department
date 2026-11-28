// Infrastructure as code (Bicep) — STUB for Phase 0.
// Reproducible infra for all environments (PLAYBOOK §5, §9.8). No manual cloud changes.
// Flesh out with real resources (Container App, SQL, Key Vault, App Insights) when the cloud exists.

@allowed(['staging', 'production'])
param environment string
param location string = resourceGroup().location

var prefix = 'app-${environment}'

// TODO: Log Analytics + Application Insights (observability.md)
// TODO: Azure Key Vault (secrets-and-rotation.md) with RBAC + managed identity
// TODO: Azure SQL (or SQL MI) with geo-backup (backup-and-recovery.md)
// TODO: Container Registry + Container App running the backend image
// TODO: Static Web App / CDN for the Angular frontend

output note string = 'Stub infra for ${prefix} in ${location}. Replace with real resources.'
