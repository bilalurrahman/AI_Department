# Data classification

Covers PLAYBOOK sections 9.1 and 9.7. **DRAFT — needs owner sign-off (section 14, Q3).**

Defines what may and may not be sent to hosted models, and how each class is handled.

| Class | Examples | May go to hosted model? | Handling |
|---|---|---|---|
| **Public** | Open-source code, public docs, marketing copy | Yes | No restriction |
| **Internal** | Internal code, specs, ADRs, non-sensitive config | Yes, via the approved gateway only | Log model + task id |
| **Confidential** | Customer business data, non-public roadmap | Only if contractually allowed; redact identifiers | Redact PII; log data class |
| **Restricted** | PII, secrets, credentials, payment data, health/gov IDs | **No** | Never in prompts or logs; vault only |

## Rules

- Default any unclassified data to **Confidential** until classified.
- Redact personal and customer identifiers before any prompt (section 9.1).
- Log which model saw which data class (model, timestamp, class, task id).
- Keep an inventory of what each agent and model provider can access (section 9.7).

## Owner decisions required before processing real data (section 14, Q3)

- [ ] May code be sent to hosted models? (default assumed: Internal = yes via gateway)
- [ ] May customer data be sent to hosted models, and under what contract terms?
- [ ] Which data classes are hard-restricted?
- [ ] Any regulatory constraints (GDPR, HIPAA, sector rules)?
