# Releases

1. Change `VersionPrefix` in `Directory.Build.props`, merge it, and wait until CI passes on `main`.
2. Publish a GitHub release with the tag `v<VersionPrefix>` on that commit. The tag alone does
   nothing.

The release builds nothing. It publishes the packages that CI built and tested for that commit on
`main`. CI signs them with a [GitHub attestation][attestation], together with `release.txt`, which
lists the tag and all the packages. The release checks every signature and that list before it
publishes the first package. If it fails halfway, run it again.

CI keeps packages for 90 days; after that, release a new commit.

To add a package, add it to the pack step in `.github/workflows/ci.yml` and to
`build/check_packages.py`.

## Setup

- The repository variable `NUGET_USER` is the NuGet.org account.
- NuGet.org has a [trusted publishing policy][trusted-publishing] for the repository, the workflow
  `release.yml` and the environment `release`, so there is no API key to store.

[attestation]: https://docs.github.com/actions/concepts/security/artifact-attestations
[trusted-publishing]: https://learn.microsoft.com/nuget/nuget-org/trusted-publishing
