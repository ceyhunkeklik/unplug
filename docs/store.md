# Microsoft Store package

Unplug is packaged as an MSIX for the Microsoft Store, where it is called **Unplug - Display Manager**. It is the same
app as the installer and the portable zip, with these differences:

- The Store installs and updates it, so it does not ask GitHub for updates and Settings has no update options
  (`StorePackage.IsCurrent`).
- **Start with Windows** turns a startup task on or off, because a package's writes to the registry's `Run` key are
  private to it and would do nothing.

The package is self-contained: it carries .NET and the Windows App SDK, so it depends on nothing that has to be
installed first. Its only restricted capability is `runFullTrust`, which every Win32 app needs.

## Build and test

```powershell
./installer/New-StorePackage.ps1
```

This needs the Windows SDK and writes one `.msix` per platform and `Unplug-<version>.msixbundle` to `dist`. They are
not signed: the Store signs them after certification.

The **Store package** workflow builds them, registers the package on x64 and ARM64, starts it and checks that it works
(`installer/Test-StorePackage.ps1`). Run it by hand and download the `unplug-store` artifact for the bundle to upload.

## Submit

1. In Partner Center, start a new submission and upload the `.msixbundle`.
2. `Identity` and `PublisherDisplayName` in `src/Unplug.App/Package.appxmanifest` must match Partner Center's
   **Product identity** page. The Store refuses a package where they differ. They are not secret.
3. The privacy policy address is `PRIVACY.md` in this repository.
