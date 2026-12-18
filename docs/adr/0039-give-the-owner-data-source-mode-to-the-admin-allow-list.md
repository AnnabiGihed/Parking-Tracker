# ADR-0039: Give the owner data source mode to the admin allow-list

- Status: Deprecated
- Deprecated because: the owner data source mode was removed with ADR-0043, follow-up A (2026-12-18)
- Date: 2026-12-06
- Deciders: Gihed Annabi

## Context

Stage S9 puts the phone behind a data source mode (`Upstream`, `ApiWithUpstreamFallback`, `Api`) that the API serves at
`GET /api/v1/client-config` (architecture 3.15, ADR-0024). Every account starts in `Upstream`. The owner's account must
switch to `ApiWithUpstreamFallback` first, after the shadow comparison passes, without a new release of the phone app.
The API has to tell the owner's account from the others. The admin role cannot do it: phone sessions never carry
`role=admin` (ADR-0038), and the owner uses the phone, not the admin web app.

## Decision

- **Selection by the admin allow-list.** An account whose subject hash is on the admin allow-list (`Admin:Subjects`,
  ADR-0037) gets `ClientConfig:OwnerDataSourceMode`; every other account gets `ClientConfig:DataSourceMode`. Both default
  to `Upstream`.
- **One check, shared.** The allow-list rules live in one class, `AdminAllowListCheck`, used by the `AdminOnly` policy and
  by the client configuration: an empty list means nobody, a `sub` that is not an account identifier (or is
  `Guid.Empty`) is not listed, and so is an unknown account.
- **No flag in the answer.** The answer carries the mode, the minimum app version and the maximum ages, and no `isOwner`
  field. An unknown account or an erased one with a valid token gets the ordinary mode, never an error.
- **Versions.** `ClientConfig:MinimumAppVersion` is the oldest app version that may run;
  `ClientConfig:LatestAppVersion` is the newest published one. Start-up refuses a minimum above the latest,
  an unknown mode and a version that is not `major.minor.build`. The minimum is raised only after the release is
  published.
- **Caching.** The answer is `Cache-Control: private, no-cache` with `Vary: Authorization`, because it depends on the
  account.

## Consequences

### Positive

- The owner switches the mode of the own account by configuration and a restart of `api`, with no release.
- A stolen phone session gains nothing: the mode is no privilege.
- The allow-list rules cannot drift between the admin policy and the client configuration.

### Negative

- Adding an account to the allow-list also gives it the owner mode; there is no way to have one without the other.
- A change of a mode needs a deployment or an environment override and a restart of `api`; there is no live switch.

## Alternatives considered

- **A separate owner list** - rejected. It is a second list to keep in step with the first, for one person.
- **The admin role claim** - rejected. Phone sessions never carry it (ADR-0038).
- **An `isOwner` flag in the answer** - rejected. The phone needs the mode, not the reason, and the flag would tell a
  stolen session which account is the owner's.
