# ITA End-to-End Tests

Automated end-to-end tests for the ITA application using Playwright and MSTest with Azure AD authentication.

## Prerequisites

- .NET 10.0 SDK

## Setup

1. **Configure test credentials:**

   ```bash
   cd InterneTaakAfhandeling.EndToEndTest
   dotnet user-secrets set "TestSettings:TEST_BASE_URL" "https://your-ita-environment-url"
   dotnet user-secrets set "TestSettings:TEST_USERNAME" "test-account@domain.com"
   dotnet user-secrets set "TestSettings:TEST_PASSWORD" "test-account-password"
   dotnet user-secrets set "TestSettings:TEST_TOTP_SECRET" "base32-encoded-secret"
   ```

2. **Install Playwright browsers (required):**

   ```bash
   dotnet build
   pwsh bin/Debug/net10.0/playwright.ps1 install
   ```

## Running Tests

```bash
# Headless mode (CI/CD)
dotnet test

# Run specific test
dotnet test --filter "CanLoginAndAccessHomePage"
```

Tests automatically handle Azure AD login and 2FA authentication.

## Ontw CI environment

The `Playwright Tests (Ontw)` GitHub Actions workflow runs the full suite on pull
requests to `main` or `master` that change E2E test files, daily at 06:00 UTC,
and on manual dispatch. It tests an existing environment and creates and deletes
test data there; configure it only for a suitable test environment.

Configure the required `*_ONTW` GitHub Actions secrets listed in
[the workflow](../.github/workflows/playwright-ontw.yaml). Set
`PLAYWRIGHT_OPENKLANTAPI_BASEURL_ONTW` to the ontw OpenKlant API URL and the
other URLs and credentials to the corresponding ontw services. The optional
`TEST_NON_BEHEERDER_MEDEWERKER_*_ONTW` secrets configure the non-admin
authorization scenarios. Secrets are not available to pull requests from forks,
so those runs cannot execute without an approved secure configuration.
