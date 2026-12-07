# Admin eligibility policy is coupled to the HTTP layer

- **Status** Open as of `d8bc043`

## Finding

`AdminAllowListCheck` reads an ASP.NET account claim, loads the account through `IUserAccountRepository`, and
checks its subject hash against the allowlist. The authorization handler and client configuration endpoint
share this class. `AdminSessionPolicy` also evaluates whether an allowlisted Google identity can start an
admin session for the supplied client audience.

## Proposed ownership

Evaluate account membership and admin session eligibility in `ParkingTracker.Backend.Application` using typed
inputs. The HTTP adapter extracts the account identity and maps the application result to authorization.
Configuration supplies the allowlist and accepted audiences from the host.

## Acceptance criteria

- The application can evaluate eligibility without an ASP.NET principal or request.
- The protected endpoints and client configuration use the same account allowlist decision.
- Admin session eligibility still requires both an allowlisted subject and an approved admin audience.

[Account allowlist check][allowlist] · [Admin session policy][policy]

[allowlist]: ../../src/Containers/API/ParkingTracker.ApiService/Features/Authentication/AdminAllowListCheck.cs
[policy]: ../../src/Containers/API/ParkingTracker.ApiService/Features/Authentication/AdminSessionPolicy.cs
