# Code signing

Every release has SHA-256 checksums (`SHA256SUMS.txt`) and a GitHub build provenance attestation. Both work without any setup. A release also needs the update key described below.

Signing the EXE files with a Windows certificate is optional, and at the moment they are not signed. Only the Microsoft Store package installs without a SmartScreen warning from the start. A signed EXE can still show one until it has built up a [reputation](https://learn.microsoft.com/windows/apps/package-and-deploy/code-signing-options).

## Update key (required)

The Lite and Portable editions install an update only if `update.json` is signed with the project's own key. The key is free. It is not a Windows certificate, so it changes nothing for SmartScreen.

- The private key is in two repository secrets: `UPDATE_SIGNING_KEY` (the whole password-protected key file) and `UPDATE_SIGNING_KEY_PASSWORD`.
- The public key is `Assets/update-public.pem` and is built into the app. `release.yml` stops if the two do not belong together.
- A second public key may sit beside it as `Assets/update-public-2.pem`. Make it with `.github/tools/new-update-key.ps1` and keep its private file offline.
- Keep the private key and its password somewhere safe outside the repository. Without them, installed versions cannot accept new updates.

## Microsoft Store

Microsoft signs the MSIX package for free when it goes through the Store, so no certificate is needed.

1. Register a developer account in [Partner Center](https://partner.microsoft.com/dashboard) and reserve the app name.
2. Build the package with `.\build.ps1 -Release`, or take `WinSmooth-Store.msix` from the release.
3. Upload it to Partner Center as it is, unsigned.
4. Do the same for every new version. The release workflow does not submit anything to the Store.

The package declares `runFullTrust`, because it is a desktop app. It is built with `-p:StoreEdition=true`, without the code for Administrator rights and the standby list.

`release.yml` never signs the MSIX. A certificate whose name differs from the publisher in the package manifest [cannot sign it](https://learn.microsoft.com/azure/artifact-signing/faq).

## Signing the EXE files with Artifact Signing

`release.yml` supports Microsoft Artifact Signing (formerly Azure Trusted Signing). It signs in to Azure without a stored password.

First check that you [can get a certificate](https://learn.microsoft.com/azure/artifact-signing/quickstart). Public Trust certificates are for organizations in the United States, Canada, the European Union, the United Kingdom, Australia, New Zealand, Japan, South Korea, Singapore, Switzerland, Norway and Israel, and for individual developers only in the United States or Canada. The service is paid monthly and needs a paid Azure subscription. Checking your identity can take up to 30 business days.

1. In the Azure portal, create an Artifact Signing account and complete the identity validation.
2. Create a Public Trust certificate profile in that account.
3. Create an app registration in Microsoft Entra with a federated credential for this repository, and give it the role **Artifact Signing Certificate Profile Signer**.
4. In the repository, open **Settings → Secrets and variables → Actions** and add:
   - the secrets `AZURE_CLIENT_ID`, `AZURE_TENANT_ID` and `AZURE_SUBSCRIPTION_ID`
   - the variables `SIGNING_ENDPOINT` (for example `https://eus.codesigning.azure.net/`), `SIGNING_ACCOUNT_NAME` and `SIGNING_CERT_PROFILE`
5. Push a version tag. The workflow signs the EXE files before it writes the checksums and publishes the release.

## Signing the EXE files with a `.pfx` certificate

`release.yml` uses this when Artifact Signing is not set up. It works only if you have the certificate as a `.pfx` file. Since June 2023 the private key of a new OV certificate must stay on a [hardware token or in a cloud HSM](https://learn.microsoft.com/windows/apps/package-and-deploy/code-signing-options), so a newly bought one usually cannot be used this way.

1. Copy the file as Base64 text:
   ```powershell
   [Convert]::ToBase64String([IO.File]::ReadAllBytes("your-cert.pfx")) | Set-Clipboard
   ```
2. In **Settings → Secrets and variables → Actions**, add it as the secret `CERT_BASE64`, and the password of the certificate as `CERT_PASSWORD`.
3. Push a version tag. The workflow signs the EXE files with `signtool.exe`, adds a DigiCert timestamp and deletes its copy of the certificate.
