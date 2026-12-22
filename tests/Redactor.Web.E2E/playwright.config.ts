import { defineConfig, devices } from '@playwright/test';

/**
 * End-to-end and accessibility tests against the real API serving the built SPA.
 *
 * The API is started on its own port with its own database and storage folder, so a run never touches
 * the development data. Build the SPA first (`npm run build` in src/Redactor.Web). Demo passwords come
 * from E2E_STAFF_PASSWORD and E2E_SUPERVISOR_PASSWORD; see docs/accessibility.md.
 */
const port = Number(process.env.E2E_PORT ?? 5299);
const baseURL = process.env.E2E_BASE_URL ?? `http://localhost:${port}`;
const connection =
  process.env.E2E_CONNECTION ??
  'Server=(localdb)\\MSSQLLocalDB;Database=RedactorE2E;Trusted_Connection=True;TrustServerCertificate=True';

export default defineConfig({
  testDir: './tests',
  fullyParallel: false,
  workers: 1,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  timeout: 60_000,
  reporter: process.env.CI ? [['list'], ['html', { open: 'never' }]] : 'list',
  use: {
    baseURL,
    channel: process.env.E2E_CHANNEL || undefined,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [
    { name: 'setup', testMatch: /auth\.setup\.ts/ },
    {
      name: 'chromium',
      use: { ...devices['Desktop Chrome'], channel: process.env.E2E_CHANNEL || undefined },
      dependencies: ['setup'],
    },
  ],
  webServer: process.env.E2E_BASE_URL
    ? undefined
    : {
        command: `dotnet run --project ../../src/Redactor.Api --no-launch-profile ${process.env.CI ? '--configuration Release --no-build' : ''}`,
        url: `${baseURL}/health/ready`,
        timeout: 180_000,
        reuseExistingServer: !process.env.CI,
        stdout: 'ignore',
        stderr: 'pipe',
        env: {
          ASPNETCORE_ENVIRONMENT: 'Development',
          ASPNETCORE_URLS: baseURL,
          ConnectionStrings__Redactor: connection,
          DemoUsers__Seed: 'true',
          DemoUsers__StaffPassword: process.env.E2E_STAFF_PASSWORD ?? '',
          DemoUsers__SupervisorPassword: process.env.E2E_SUPERVISOR_PASSWORD ?? '',
          // Each test signs in through the API; the per-address login limit is for people.
          Auth__LoginAttemptsPerMinute: '1000',
          Storage__Root: '.storage/e2e-documents',
          Processing__PollInterval: '00:00:01',
        },
      },
});
