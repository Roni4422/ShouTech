# Branches, Cost Centers and Secure Network Architecture

Status: implementation baseline and acceptance contract for the `reduce` branch.
This document is a design/verification contract, not a claim that the features below are complete.

## 1. Current verified baseline

- Company configuration has a `BranchesSettings` object and `BranchInfo` entries (`app/AppConfig.cs`). This is configuration data, not proof of transactional branch isolation.
- Cost-center master data and allocation tables are present in the SQLite and PostgreSQL card migrations (`dba/mig/sqlite/card.sql`, `dba/mig/postgresql/card.sql`).
- The cost-center card (`app/Views/CcCard.cs`) uses `MasterCardService` for load/save/delete, parent selection, and live balances; it is not a placeholder UI.
- Journal posting calls the shared cost-center validation/allocation logic in `src/Infra/GlPosting.cs`; journal persistence invokes it from `src/Infra/JrnRp.cs`.
- Posting allocations are persisted in `journal_line_cost_splits`; budgets can be dimensioned by cost center and project.
- Existing automated coverage includes `MasterCardServiceTests.CostCenter_RoundTrip_TreeLevels_AndDuplicateGuard`, `Allocation_RequiresTotal100_AndPersistsLines`, and posting-completeness tests for invalid center assignments. The remaining cost-center work is an audit of every posting producer/report and provider-parity/upgrade coverage, not a rewrite of the master card.
- Commercial document models currently carry a free-form `BranchName` through parts of the sales chain. This is useful display/context data but is not a stable branch foreign key, authenticated branch scope, or proof of branch isolation.
- The application has online-service endpoint and sync interval settings (`app/AppConfig.cs`) and an outbound-message viewer (`app/Views/PosSyncWin.cs`). These are not, by themselves, a secure multi-branch data synchronization implementation.
- No completed branch master / branch-scoped authorization / branch-aware document lifecycle / secure VPN provisioning workflow has been verified. Do not describe branch support or VPN as complete.

## 2. Company and branch model

A company remains the legal and accounting boundary. A branch is an operational boundary within one company.

Required branch master fields:
- Stable branch ID, company ID, unique branch code per company, English name, optional localized display name, active/deleted state.
- Optional parent branch for a branch hierarchy; no cross-company parent links.
- Main branch seeded for existing companies during migration, preserving all existing records.
- Branch-specific warehouses, cash/bank accounts, document numbering series, and user assignments where enabled.

Branch rules:
- Every operational document and stock/cash movement must carry company ID and branch ID.
- Branch ID must be resolved from the authenticated user's permitted branch context, never trusted solely from a client-supplied value.
- A user may have one or several permitted branches. A company administrator may grant cross-branch access explicitly.
- Company-wide master data (such as the chart of accounts and tax setup) remains shared unless a deliberate policy says otherwise.
- Inter-branch stock transfers must create linked issue/receipt legs with a common transfer reference and auditable in-transit state; never silently edit stock balances.
- Branch-level document numbering must be unique under the chosen scope and concurrency-safe. Existing company-level numbering and historic documents must remain valid.
- Reports must support current branch, selected branches, and company consolidation. Consolidated reports must avoid double-counting transfer legs.
- Branch closure/deactivation must not delete history or permit new postings.

## 3. Cost-center model

Cost centers are analytical dimensions, not synonyms for branches:
- One branch may own multiple cost centers; a company may also define company-wide cost centers.
- A cost center can be hierarchical (group and leaf). Only active leaf centers may receive postings.
- A journal/document line may be assigned to one center or distributed through a validated allocation whose percentages total exactly 100%.
- Allocation results must be persisted transactionally with posting and remain immutable after posting; corrections use reversal/correction entries.
- Cost-center validation must apply consistently to manual journals and every document-generated posting path.
- Support optional branch ownership on a cost center, but reject posting a branch-owned center from another branch unless the user has an explicit cross-branch permission.
- Reports: actuals, budget vs actual, period comparison, branch x cost center, account x cost center, and project x cost center.
- Cost-center master, allocation, posting split, and budget behavior must remain provider-parity tested on SQLite and PostgreSQL.

## 4. Secure connectivity model

Recommended deployment:
- Branch devices connect to a private company network through WireGuard or IPsec site-to-site VPN.
- Desktop clients communicate with an authenticated application service over TLS 1.2+ (prefer TLS 1.3 where supported). Do not expose database listener ports to the public internet.
- PostgreSQL accepts connections only from the application-service network and enforces certificate validation; never silently downgrade TLS.
- Each installation/device receives a revocable device identity and certificate. Store private keys using Windows DPAPI / protected OS storage; never commit secrets or place them in plain configuration.
- Apply least-privilege service identities, firewall allow-lists, rate limits, lockout, audit logging, and certificate rotation/revocation.
- VPN is network transport, not application authorization: company, branch, user, device, and operation authorization must still be checked by the service.

## 4.1 SQLite deployment decision for multi-branch companies

Opening branches does not by itself require a database-engine migration. SQLite remains supported under two explicit topologies:

1. **Central SQLite behind an application service:** keep the SQLite file on the same host as the service. Branch clients call authenticated service APIs; they never open the database file or access it through SMB/NFS/VPN. WAL can improve local reader/writer concurrency, but each database file still serializes writers.
2. **One local SQLite database per branch with synchronization:** each branch can continue explicitly approved offline operations. Synchronization requires a durable outbox/inbox, globally unique operation IDs, idempotent acknowledgements, branch-scoped numbering, explicit conflict rules, and auditable corrections.

**Prohibited topology:** do not place one SQLite database file on a network share and let multiple branch PCs open it directly. SQLite WAL requires processes to share memory on the same host and does not work over a network filesystem. Network filesystem locking can also be unreliable.

**PostgreSQL selection gate:** recommend central PostgreSQL when the company needs many concurrent writers, a shared live dataset across sites, or higher central concurrency. Keep its listener accessible only from the application-service network; branch clients must not connect directly.

The company database choice remains exclusive: one company uses either SQLite or PostgreSQL for its authoritative store, never both as co-equal sources of truth. A local SQLite cache/outbox in a PostgreSQL deployment is permitted only as a client-side cache/queue, not as a second authoritative company database.

### Deployment acceptance tests

- SQLite central mode: all remote operations go through the service; database file is local to the service host; concurrent branch posting is safely serialized and retryable.
- SQLite branch mode: disconnect/reconnect, duplicate/reordered delivery, interrupted upload, idempotent retry, and conflicting document edits are tested.
- Setup/diagnostics warn against unsupported network-share database paths.
- PostgreSQL mode: TLS and device/user/branch authorization are enforced at the service boundary; no public database port is required.

## 5. Offline operation and synchronization

The system must define explicit offline behavior before enabling writes from multiple branches:
- Use a durable local outbox with globally unique operation IDs, idempotency keys, payload version, company/branch/device identity, creation time, and dependency references.
- Server acknowledgements are durable. Retrying an operation must never post it twice.
- Use server-issued document-number reservations or branch-specific sequences with collision-proof allocation; do not rely on unsynchronized local counters.
- Immutable posted financial/stock events are append-only. Resolve conflicts through correction/reversal workflows, not last-write-wins.
- Master-data conflicts require explicit merge/reject policies and audit events.
- Sync checkpoints, retries with bounded backoff, dead-letter handling, integrity checks, and operator-visible conflict resolution are required.
- A disconnected branch may continue only operations explicitly supported offline. Block actions whose correctness depends on unavailable central state (for example, shared credit limits or globally constrained stock).

## 6. Delivery sequence

1. Finish cost-center coverage audit: enumerate every posting producer and report; add missing negative-path and SQLite/PostgreSQL parity tests without duplicating the existing card/service.
2. Implement a stable branch master (ID + company ID + code) and main-branch backfill in both providers. Replace free-form branch identity progressively with branch IDs; add user/branch assignments and enforce branch scope in repositories.
3. Add branch context to document numbering, stock, cash/bank, journals, and reporting; then add inter-branch transfer workflow.
4. Add application-service authentication, device identity, TLS enforcement, and deployment firewall/VPN guidance.
5. Implement durable offline outbox/inbox, idempotency, conflict policies, and sync observability.
6. Run SQLite/PostgreSQL migration parity, upgrade tests against existing databases, branch-isolation tests, cost-center posting tests, security tests, and multi-device sync fault-injection tests.

## 7. Acceptance gates

Do not mark the capability complete until all applicable gates pass:
- Existing company data upgrades without loss and is assigned to the main branch.
- Cross-company and unauthorized cross-branch reads/writes are denied at repository/service boundaries.
- Every posted document, journal, cash movement, and stock movement has a valid branch context.
- Concurrent numbering from multiple devices cannot collide.
- Inter-branch transfer preserves stock and valuation and is traceable end to end.
- Cost-center allocation totals, leaf/active validation, and required-center rules are enforced consistently.
- Offline retries are idempotent; duplicate delivery and interrupted sync do not duplicate postings.
- Invalid, expired, or revoked device certificates are rejected; no plaintext public database access exists.
- SQLite and PostgreSQL behavior and migration results are equivalent.
