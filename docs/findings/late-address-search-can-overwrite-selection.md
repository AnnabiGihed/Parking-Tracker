# A late address search can overwrite a newer map selection

- **Priority** P2
- **Status** Fixed (T14). A newer action drops the running search.

## Finding

`SearchViewModel.SubmitAsync` starts a network request and applies the response when it arrives. While the
request is pending, editing the text, picking another address, or tapping the map leaves the old request
eligible to update the screen. A late response can move the pin back, reopen the results, or show an error
for an address the user has left behind.

## Proposed fix

Invalidate a submitted search when a newer action supersedes it. Cancel its request where possible and check
that it is still current before applying a result or showing an error.

## Acceptance criteria

With the first search response delayed, verify that a later text edit, address pick, or map tap remains in
effect after the response arrives. Out-of-order responses from two submissions leave the newest result visible.

[Search view model][search] · [Map page][map]

[search]: ../../src/Containers/UI/Core/ParkingTracker.ViewModels/Features/SpotCheck/Search/SearchViewModel.cs
[map]: ../../src/Containers/UI/Core/ParkingTracker.Shared/Features/SpotCheck/Pages/Home.razor.cs
