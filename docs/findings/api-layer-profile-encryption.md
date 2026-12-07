# Profile encryption lives in the API project

- **Status** Open as of `d8bc043`

## Finding

`ProfileCipher` implements profile encryption and decryption in `ParkingTracker.ApiService`. It owns the key
selection, encrypted payload format, and binding of ciphertext to the account, revision, and schema version.
The profile query and command handlers already use the `IProfileCipher` abstraction in
`ParkingTracker.Backend.Application`.

## Proposed ownership

Keep the interface in backend application and place the implementation in server infrastructure. Register
the implementation in the web host's composition root.

## Acceptance criteria

- The API controller project contains no profile cryptography or key management implementation.
- Existing encrypted profiles remain readable, including profiles encrypted with the previous key.
- Profile requests retain their current contract and behavior.

[Cipher implementation][cipher] · [Application interface][port]

[cipher]: ../../src/Containers/API/ParkingTracker.ApiService/Features/Profiles/ProfileCipher.cs
[port]: ../../src/Core/ParkingTracker.Backend.Application/Features/Accounts/Abstractions/IProfileCipher.cs
