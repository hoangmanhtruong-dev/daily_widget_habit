---
trigger: always_on
description: Automatically increment the MSIX package version whenever releasing or packaging a new build after code changes.
---

# Release & MSIX Auto-Versioning Rule

Whenever code in this repository has been modified and the user asks to **package, build an installer, or release a new version** (Store MSIX or sideload test MSIX):

1. **Always increment the MSIX version before packing** (e.g., bump the 4th segment `Major.Minor.Build.Revision`: `5.0.0.0` → `5.0.0.1` → `5.0.0.2`, unless the user specifies a Major/Minor bump). Never reuse an already-packaged version number, because Windows App Installer cannot perform an in-place update over an installed MSIX with the same version.
2. **Persist the new version** by updating the default `$Version` parameter in `build/package-store.ps1` (and matching `AppxManifest.xml` during packing) so the repository always tracks the latest released version.
3. **Separate Store vs Pro Test builds strictly:**
   - Clean Store MSIX (unsigned, **never** define `PRO_TEST_BUILD`): `artifacts/store/HabitGrid_<Version>_x64.msix`.
   - Local QA Pro Test MSIX (compiled with `-p:DefineConstants=PRO_TEST_BUILD`, signed SHA-256 with the trusted Publisher cert `2797A10032BDEB5FE8E37B5AA8FEEF1B10547E68`): `artifacts/test/HabitGrid_<Version>_x64_pro_test_signed.msix`.
4. **Always verify** the signed test MSIX with `signtool verify /pa /v` and report clickable `file:///` links to the newly versioned `.msix` files.
