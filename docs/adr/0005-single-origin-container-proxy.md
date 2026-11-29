# ADR 0005: Containers serve the SPA and API from one origin via nginx

Status: Accepted
Date: 2026-11-29

## Context

Spec 005 containerises the Waitlist product for local deployment. The Angular app calls the API with
**same-origin relative URLs** (`/waitlist`, `/waitlist/{code}`, `/waitlist/stats`) — a deliberate
choice from the UI slice, documented in `waitlist.service.ts`. In containers the UI and the API are
separate images on separate ports, so something has to decide how the browser reaches the API. The
options differ sharply in how much they leak deployment detail into the application code.

## Options considered

1. **nginx serves the SPA and reverse-proxies the API (single origin).** Pros: the browser only ever
   sees one origin, so the existing relative URLs work unchanged — **no frontend code change and no
   CORS configuration anywhere**; it mirrors how a real ingress or Azure Front Door would front both
   services, so local and cloud topologies match; the API needs no knowledge of the UI. Cons: one
   more config file (`nginx.conf`) to maintain.
2. **Publish the API on its own port and give the frontend a configurable API base URL.** Pros: no
   proxy layer. Cons: requires an environment-specific base URL baked into or injected at the
   frontend build, **plus CORS configuration on the API** (an allow-list that then differs per
   environment) — new security surface and a frontend change, to solve a problem the proxy removes
   entirely. Rejected.
3. **Serve the Angular bundle as static files from the .NET app.** Pros: one container, one origin.
   Cons: couples the two build pipelines into one image, loses the independent `frontend` CI job and
   independent deploys/scaling, and makes the .NET app responsible for SPA fallback routing.
   Rejected.

## Decision

Option 1. The frontend image is nginx serving the built Angular bundle, with `location /waitlist` and
`location = /health` proxying to the `api` service on port 8080, and `try_files $uri $uri/ /index.html`
giving unmatched paths to the Angular router. Only the `web` container publishes a host port; the API
and SQL Server stay on the internal network. The same shape carries over to Kubernetes, where `web`
fronts `api` behind a Service/Ingress.

## Consequences

- **No application code changed** to containerise the product — the relative-URL decision from the UI
  slice paid off exactly as intended.
- **No CORS configuration exists anywhere**, so there is no allow-list to get wrong per environment
  and no preflight surface to reason about.
- The API is not reachable from the host at all in the compose stack; it is only addressable through
  the proxy, which narrows the local attack surface and matches the production topology.
- `nginx.conf` becomes part of the deployment contract: adding a new top-level API route means adding
  a matching `location` block. Routes under `/waitlist` are already covered by the prefix match, so
  this only bites for a genuinely new path prefix — noted in the product README.
- Revisit if the UI and API ever need to live on different domains (e.g. a separately hosted
  marketing site calling the API), at which point CORS becomes unavoidable and deliberate.
