# ADR-0059: Accept the last refresh token again after a lost answer

- Status: Accepted
- Date: 2026-12-29
- Deciders: Gihed Annabi
- Supersedes: ADR-0014 (in part: presenting a rotated token always revokes the whole family)
- Related: [ADR-0014](0014-sign-in-with-google-directly-and-issue-api-tokens-without-keycloak.md),
  [ADR-0038](0038-start-admin-sessions-only-from-the-admin-client.md)

## Context

A refresh token is used once. The server replaces token 1 by token 2 and stores only hashes, so it can never send
token 2 a second time. A phone loses its connection often: in a car park, in a tunnel, or when Android stops the app.
When the answer with token 2 is lost, the phone still holds token 1. Its next refresh presents a rotated token, the
server takes it for a theft, and the driver must sign in again.

A second fault had the same effect. When a refresh was valid but another request changed the account first, the server
answered `401`. The phone deletes its tokens after a `401`, although they were still good.

Options considered:

1. Keep the strict rule and accept the lost sign-ins.
1. Accept a rotated token again for a short time.
1. Accept the last rotated token again for as long as its successor was never used.

## Decision

We adopt option 3 for the sessions of drivers.

1. A rotated token is accepted again when it is the last rotated one of its family, its family still holds an unused
   token, and it has not reached its sliding or absolute expiry.
1. Accepting it revokes the unused successor and issues a new one. The absolute expiry of the family stays the same.
1. Any other rotated token revokes the whole family. So does a token that a repeat replaced, when it appears after all.
1. Each rotation in a family is recorded later than the one before, at least 1 ms, also when the clock steps back.
1. An admin session keeps the strict rule. Signing in again costs an admin little, and an admin token can do more.
1. A valid refresh that cannot be saved answers `409`, not `401`, and the client keeps its token.
1. Each accepted repeat is logged as `refresh.repeated`, without the token.

The database schema does not change.

## Consequences

### Positive

- A lost answer no longer signs a driver out, however long the phone stays offline within the expiry.
- Two requests that race no longer sign a driver out.
- The family still has one usable token at any moment.

### Negative

- A stolen token 1 is noticed later. If a thief presents it before the phone uses token 2, the server accepts it. The
  phone's next refresh with token 2 then revokes the family. If that phone never comes back, the thief keeps the session
  until it expires, as with a stolen unused token today.
- If the thief presents token 1 once and the phone repeats token 1 later, the thief loses the session, but nobody is
  told. The log line is the only trace.
- A delayed copy of a request that arrives after the phone got its answer can replace the token the phone holds. The
  phone's next refresh then ends the session.
- A clean-up of `device_sessions` must delete whole families only.

## Alternatives considered

- **Keep the strict rule** - rejected. Drivers are signed out in the places where they park.
- **A short time limit** - rejected. A phone that lost its answer in a car park often comes back hours later, so the
  fault would stay. The use of the successor is a better sign than a clock.
- **Store the successor so that the server can send it again** - rejected. The server would then hold a usable token.
