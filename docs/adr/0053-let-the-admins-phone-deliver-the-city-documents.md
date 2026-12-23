# ADR-0053: Let the admin's phone deliver the City documents

- Status: Accepted
- Date: 2026-12-23
- Deciders: Gihed Annabi

## Context

The City of Brussels has accepted no connection from our server since 17 December 2026. The server now tries once a
month (ADR-0052), and City answers stop on 30 January 2027 without a succeeded check. The admin's phone uses another
internet connection and can fetch the eleven documents, about 0.6 MB together. No other official source publishes the
resident sectors of the City.

Forces:

- A phone session never becomes an admin session (ADR-0038), and the proxy closes `/api/v1/admin` to the internet.
- The phone keeps no database and no driver data (ADR-0043).
- What a sector answer says comes from these documents, so whoever can deliver them can change answers.

Options considered:

1. The admin's phone delivers the documents when the server asks.
1. Any user's phone delivers them.
1. The server gets a second IP address.
1. The server keeps answering without a successful check.

## Decision

We let the phone of an account on the admin allow-list, and no other phone, deliver the documents.

- `GET /api/v1/client-config` lists `cityDocumentsWanted` for that account only, when the last check of the City
  documents or rebuild of the City sectors failed because the site could not be read, and only the documents that are
  still missing. While the last failure of the rebuild is a refusal by the parser or a guard, nothing is asked for.
- The app fetches each listed document from `https://www.bruxelles.be` without its sign-in and without following a
  redirect, holds it in memory, and sends it with `PUT /api/v1/city-documents`. After a failure it waits a day.
- A new policy, `CityDocumentsCourier`, checks the allow-list on every request and asks for no admin role. It grants
  nothing else.
- The server accepts only the addresses of the published sectors, only a PDF, at most 2 MiB, and computes the SHA-256
  itself. It never fetches an address a phone gives.
- A document stays usable for 24 hours. The jobs use a delivery only when it is complete; they never mix it with the
  City's website. The last document asks for the rebuild of the City sectors, a succeeded rebuild asks for the check,
  and a succeeded check deletes the delivery once the sectors were verified since it arrived. A check that runs before
  the rebuild keeps it.
- The guards of the sector builder apply to delivered documents as to downloaded ones.

## Consequences

### Positive

- The City answers can continue while the City refuses the server, with no new server, address or contract.
- The documents travel only when the server's own try failed, and the phone stores nothing.

### Negative

- The server trusts what the admin's signed-in phone sends. Someone who takes over that phone or account can deliver a
  false street list. The guards catch a broken list and a large loss of streets, not a careful change.
- It needs a person: nothing happens until the admin opens the app.
- If the City also refuses the phone's connection, the City answers still stop after 45 days.
- The request limit of the proxy is higher for one route, and the server needs `provision.sh` once to apply it.
- A check that never succeeded on a server has no dataset to mark as failed, so only the failure of the sector rebuild
  asks for the documents there.

## Alternatives considered

- **A second IP address** - rejected. It works around what may be a deliberate refusal, costs money, and the next
  address can be refused as well.
- **Any user's phone** - rejected. Every account could then change the answers of all users.
- **Answering without a check** - rejected. A changed street list would go unnoticed for ever, and the app would answer
  as if it knew.
