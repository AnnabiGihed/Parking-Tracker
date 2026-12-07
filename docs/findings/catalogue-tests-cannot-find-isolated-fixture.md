# Catalogue tests cannot find their fixture with isolated output

- **Priority** P2
- **Status** Open as of `8fb7963`

## Finding

The Open EV Data parser tests look for their sample file by walking upward from the test assembly directory.
When `dotnet test --artifacts-path` places the assembly outside the checkout, the directory walk cannot reach
the fixture. The repository uses this build option to verify changes while another process uses its usual output.

During the worktree review, five fixture tests failed with `FileNotFoundException`. After the sample was
copied into the temporary build tree, all 147 upstream tests passed. Those counts describe the reviewed
worktree build. The current branch still uses the same upward directory search.

## Proposed fix

Declare the sample as a test project item copied to the output directory. Resolve its path relative to
`AppContext.BaseDirectory`.

## Acceptance criteria

Run the upstream test project with its normal output and with `--artifacts-path` set outside the checkout.
The fixture tests pass in both locations using the files produced by the build.

[Parser tests][tests] · [Sample fixture](../../test/fixtures/open-ev-data/ev-data.sample.json)

[tests]: ../../test/Infrastructure/ParkingTracker.Infrastructure.Upstream.Tests/Features/VehicleCatalogue/OpenEvDataParserTests.cs
