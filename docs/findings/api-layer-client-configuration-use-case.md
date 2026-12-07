# The client configuration controller implements the use case

- **Status** Open as of `d8bc043`

## Finding

`ClientConfigController` reads server options, checks the account's admin allowlist membership, chooses the
owner or default data source mode, and assembles source freshness limits. The controller performs the
use case directly even though it already receives the application's query sender.

## Proposed ownership

Add a backend application query that returns the effective mode, minimum supported app version, and
freshness limits. The controller dispatches the query, maps the transport record, and sets the HTTP headers.

## Acceptance criteria

- The controller no longer reads options or evaluates which client configuration applies.
- The query covers the owner, ordinary account, and unresolved account cases.
- Preserve the response fields, the default mode for unresolved accounts, and the cache headers.

[Client configuration controller][controller] · [Owner mode decision][decision]

[controller]: ../../src/Containers/API/ParkingTracker.ApiService/Features/ClientConfig/ClientConfigController.cs
[decision]: ../adr/0039-give-the-owner-data-source-mode-to-the-admin-allow-list.md
