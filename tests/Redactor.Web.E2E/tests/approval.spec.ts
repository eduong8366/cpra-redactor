import { expect, test } from '@playwright/test';
import {
  createRequest,
  decideAll,
  expectNoAxeViolations,
  staff,
  supervisor,
  tabTo,
  uploadSample,
} from './helpers';

test.use({ storageState: staff.storageState });

// The S9 demo: Staff submits, a Supervisor approves and exports, and the verified PDF downloads.
test('submits, approves, exports and downloads with the keyboard', async ({ page, browser }) => {
  const requestId = await createRequest(page);
  const documentId = await uploadSample(page, requestId);
  await decideAll(page, documentId);

  // Staff: submit the decided review.
  await page.goto(`/documents/${documentId}`);
  const panelStatus = page.locator('app-workflow-panel .confirmation');
  await expect(page.getByRole('heading', { name: 'Approval and export' })).toBeVisible();
  await expectNoAxeViolations(page, 'the approval panel, ready to submit');
  await tabTo(page, 'app-workflow-panel button.button');
  await expect(page.locator(':focus')).toHaveText('Submit for approval');
  await page.keyboard.press('Enter');
  await expect(panelStatus).toHaveText('Submitted for approval.');
  await expect(page.locator('#workflow-heading')).toBeFocused();
  await expect(page.getByText('so its decisions can no longer be changed')).toBeVisible();

  // Supervisor: return needs a comment; approve; export.
  const context = await browser.newContext({ storageState: supervisor.storageState });
  const boss = await context.newPage();
  await boss.goto(`/documents/${documentId}`);
  const bossStatus = boss.locator('app-workflow-panel .confirmation');
  await expect(boss.locator('#workflow-comment')).toBeVisible();
  await expectNoAxeViolations(boss, 'the approval panel, awaiting a decision');

  await tabTo(boss, 'app-workflow-panel .button--secondary');
  await boss.keyboard.press('Enter');
  await expect(boss.locator('#workflow-comment')).toBeFocused();
  await expect(boss.locator('#workflow-comment-error')).toHaveText(
    'Say what the reviewer should change.',
  );
  await expectNoAxeViolations(boss, 'the approval panel with a comment error');

  await tabTo(boss, 'app-workflow-panel .workflow-decision button.button:not(.button--secondary)');
  await boss.keyboard.press('Enter');
  await expect(bossStatus).toHaveText('Approved. The document can now be exported.');

  await tabTo(boss, 'app-workflow-panel button[aria-describedby="export-hint"]');
  await boss.keyboard.press('Enter');
  await expect(bossStatus).toHaveText(
    'Export ready. Every check passed; the redacted PDF can be downloaded.',
    { timeout: 30_000 },
  );
  await expect(boss.locator('#export-report-heading')).toBeFocused();
  await expect(boss.locator('.export-report tbody tr')).toHaveCount(9);
  await expect(boss.locator('.export-report tbody')).not.toContainText('Failed');
  await expectNoAxeViolations(boss, 'the export report');

  const download = boss.waitForEvent('download');
  await tabTo(boss, 'a[download]');
  await boss.keyboard.press('Enter');
  expect((await download).suggestedFilename()).toBe('dev-010-redacted.pdf');

  await context.close();
});
