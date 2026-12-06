# ADR-0038: Start admin sessions only from the admin client

- Status: Accepted
- Date: 2026-12-05
- Deciders: Gihed Annabi
- Supersedes: the shared-audience part of ADR-0037

## Context

ADR-0037 gated the S6 admin endpoints with an allow-list and left out a separate admin audience: the phone's Google
client and the admin shared one audience, and the `role` claim came from the allow-list at every sign-in and refresh.
That was acceptable while no admin app existed. The admin web app of S8 has its own Google Web client (ADR-0014,
ADR-0017), and a phone token that carries the admin role would let a stolen phone session reach the admin endpoints
for as long as its family lives (up to 90 days), where the owner expects the admin web app to be the only door.

## Decision

- **Admin audiences.** The new setting `Authentication:Google:AdminAudiences` lists the client identifiers of the admin
  web app. The ID token validator accepts the union of `Audiences` and `AdminAudiences`, and the validated identity
  carries the audience of the token: `aud` when it is a string, `azp` when it is a list. The start-up check refuses an
  identifier that is in both lists, and a blank admin entry, outside Development. An empty `AdminAudiences` is allowed:
  nobody can then start an admin session.
- **Admin session flag.** `DeviceSession` gains `AdminSession`. A sign-in sets it when the subject is on the allow-list
  and the token's audience is an admin audience (the port `IAdminSessionPolicy`). The flag belongs to the family: a
  rotation copies it, so a refresh keeps the role of the session it renews and never gains or loses it. The column is
  added by the migration `AddAdminSessions`, with the default `false`, so existing sessions stay ordinary.
- **Access token.** `IAccessTokenIssuer` takes the flag and writes `role` = `admin` only when it is true. The access
  token audience stays `parkingtracker-api`; the role is the only difference between the two kinds of session.
- **Per-request check unchanged.** The `AdminOnly` policy still needs the role and a subject on the allow-list on every
  request, so a removal from the list still closes the access at the next request.

## Consequences

### Positive

- A phone session, stolen or not, never reaches the admin endpoints, even for an allow-listed owner.
- The decision is made once, at sign-in, in one place, and is visible in the database.

### Negative

- Until `AdminAudiences` is filled, nobody can use the admin endpoints; the admin app and the setting arrive together.
- A change of the allow-list or of the audiences applies to new sign-ins; an existing admin session keeps its flag until
  its family ends, although the per-request allow-list check still applies at once.
- One more column and one more port to maintain.

## Alternatives considered

- **A separate access token audience for the admin** - rejected. It needs a second JWT bearer scheme for the same keys and
  gives nothing the role claim does not, since the admin policy already checks the claim and the allow-list.
- **Decide the role from the audience at every refresh** - rejected. The refresh request carries no ID token, so the
  audience of the original sign-in has to be stored, which is what the flag does.
- **Keep the shared audience and rely on the allow-list alone** - rejected. It leaves the phone as a way in.
