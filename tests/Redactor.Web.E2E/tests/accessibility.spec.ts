import { expect, test } from '@playwright/test';
import {
  createRequest,
  expectNoAxeViolations,
  sampleName,
  staff,
  supervisor,
  uploadSample,
} from './helpers';

// axe checks each page in the states a reviewer sees: empty, with errors, with results, and while
// drawing. Zero violations is the bar (WCAG 2.1 A and AA rules).

test.describe('signed out', () => {
  test.use({ storageState: { cookies: [], origins: [] } });

  for (const [path, heading] of [
    ['/', 'CPRA Redaction Assistant'],
    ['/login', 'Sign in'],
    ['/status', 'System status'],
    ['/no-such-page', 'Page not found'],
  ]) {
    test(`${path} has no axe violations`, async ({ page }) => {
      await page.goto(path);
      await expect(page.getByRole('heading', { level: 1 })).toContainText(heading);
      await expectNoAxeViolations(page, path);
    });
  }

  test('the login form with errors has no axe violations', async ({ page }) => {
    await page.goto('/login');
    await page.getByRole('button', { name: 'Sign in' }).click();
    await expect(page.locator('.error-summary')).toBeFocused();
    await expectNoAxeViolations(page, 'login with errors');
  });
});

test.describe('staff', () => {
  test.use({ storageState: staff.storageState });

  test('request pages have no axe violations', async ({ page }) => {
    await page.goto('/requests');
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Records requests');
    await expectNoAxeViolations(page, 'request list');

    await page.goto('/requests/new');
    await page.getByRole('button', { name: /create/i }).click();
    await expect(page.locator('.error-summary')).toBeVisible();
    await expectNoAxeViolations(page, 'new request with errors');

    const requestId = await createRequest(page);
    await uploadSample(page, requestId);
    await page.goto(`/requests/${requestId}`);
    await expect(page.getByText('dev-010.pdf')).toBeVisible();
    await expectNoAxeViolations(page, 'request with a document');
  });

  test('the review screen has no axe violations in any state', async ({ page }) => {
    const requestId = await createRequest(page);
    const documentId = await uploadSample(page, requestId);
    await page.goto(`/documents/${documentId}`);
    await expect(page.getByRole('listbox')).toBeVisible();
    await expectNoAxeViolations(page, 'review, text view');

    await page.getByRole('option').first().click();
    await page.getByText('Keyboard shortcuts').click();
    await page.getByLabel('Text to redact').fill(sampleName);
    await expect(page.getByRole('group', { name: 'Matches to redact' })).toBeVisible();
    await expectNoAxeViolations(page, 'review with a selection, settings and search results');

    await page.getByRole('button', { name: /^Redact/ }).click();
    await expect(page.locator('.manual-panel .error-summary')).toBeFocused();
    await expectNoAxeViolations(page, 'manual redaction with errors');

    await page.getByLabel('Page images').check();
    await expect(page.locator('canvas')).toBeVisible();
    await expect(page.locator('.overlay-box').first()).toBeVisible();
    await expectNoAxeViolations(page, 'review, page view');

    await page.getByRole('button', { name: 'Draw a redaction box' }).click();
    await expect(page.locator('#draft-box')).toBeFocused();
    await expectNoAxeViolations(page, 'review, drawing a box');
  });
});

test.describe('supervisor', () => {
  test.use({ storageState: supervisor.storageState });

  test('supervisor pages have no axe violations', async ({ page }) => {
    await page.goto('/audit');
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Audit log');
    await expectNoAxeViolations(page, 'audit log');

    await page.goto('/holidays');
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Holiday calendar');
    await expect(page.locator('tbody tr').first()).toBeVisible();
    await expectNoAxeViolations(page, 'holiday calendar');

    await page.getByRole('button', { name: 'Remove', exact: false }).first().click();
    await page.getByRole('button', { name: 'Add holiday' }).click();
    await expect(page.locator('.error-summary')).toBeFocused();
    await expectNoAxeViolations(page, 'holiday calendar with a confirmation and errors');
  });
});
