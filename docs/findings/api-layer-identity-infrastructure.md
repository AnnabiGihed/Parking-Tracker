# Server identity infrastructure lives in the API project

- **Status** Open as of `d8bc043`

## Finding

`GoogleIdTokenValidator`, `AccessTokenIssuer`, and `SubjectHasher` implement backend application interfaces
inside `ParkingTracker.ApiService`. They own Google identity integration, token issuance and signing, and
stable subject hashing. `SigningKeyRing` supplies the signing and validation keys.

## Proposed ownership

Move identity integration and cryptographic implementations to server infrastructure. Keep the interfaces
in backend application and keep ASP.NET bearer authentication registration in the web host. The Android app
references `ParkingTracker.Infrastructure`, so put these implementations in infrastructure used only by the
server.

## Acceptance criteria

- The API controller project has no implementation of Google identity integration, token issuance, or subject hashing.
- Preserve the token contract, current and previous key behavior, and existing subject hashes.
- The Android app gains no dependency on server identity infrastructure.

[Authentication registrations][auth] · [Android project references][android]

[auth]: ../../src/Containers/API/ParkingTracker.ApiService/Features/Authentication/AuthenticationExtensions.cs
[android]: ../../src/Containers/UI/Hosting/ParkingTracker.App/ParkingTracker.App.csproj
