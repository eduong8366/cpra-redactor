import { expect, test } from '@playwright/test';
import { createRequest, sampleName, staff, tabTo, uploadSample } from './helpers';

test.use({ storageState: staff.storageState });

// The S8 demo: review a document and add manual redactions with the keyboard only.
test('reviews a document and adds manual redactions with the keyboard only', async ({ page }) => {
  const requestId = await createRequest(page);
  const documentId = await uploadSample(page, requestId);
  await page.goto(`/documents/${documentId}`);
  const status = page.locator('app-document-view > .confirmation');

  // Decide the first two suggestions with the single-key shortcuts.
  await tabTo(page, '[role="option"][tabindex="0"]');
  await page.keyboard.press('a');
  await expect(status).toContainText('Accepted item 1.');
  await expect(page.getByRole('option').nth(1)).toBeFocused();
  await page.keyboard.press('r');
  await expect(status).toContainText('Rejected item 2.');
  await page.keyboard.press('ArrowUp');
  await page.keyboard.press('ArrowUp');
  await page.keyboard.press('u');
  await expect(status).toContainText('Item 1 is pending again.');

  // A name the rules do not look for: find both occurrences and redact them.
  await tabTo(page, '#manual-query');
  await page.keyboard.type(sampleName);
  await expect(page.locator('.manual-match-list input:checked')).toHaveCount(2);
  await expect(page.getByRole('status').filter({ hasText: /2 matches/ })).toBeVisible();
  await tabTo(page, '#manual-category');
  await page.keyboard.type('Name of');
  await expect(page.locator('#manual-category')).toHaveValue('PERSON_NAME');
  await tabTo(page, '.manual-form button[type="submit"]');
  await page.keyboard.press('Enter');
  await expect(status).toContainText('Added 2 redactions as Name of a private person, accepted.');
  await expect(page.locator('[role="option"][aria-selected="true"]')).toContainText(sampleName);

  // A box on the page image, placed and sized with the keyboard.
  await tabTo(page, 'input[value="text"]');
  await page.keyboard.press('ArrowDown');
  await expect(page.locator('canvas')).toBeVisible();
  await tabTo(page, '#draw-toggle');
  await page.keyboard.press('Enter');
  await expect(page.locator('#draft-box')).toBeFocused();
  await page.keyboard.press('ArrowUp');
  await page.keyboard.press('Shift+ArrowRight');
  await expect(page.locator('#draft-position')).toHaveText(
    'Box on page 1: 35% from the left, 44% from the top, 31% wide and 5% high.',
  );
  await page.keyboard.press('Enter');
  await expect(page.locator('#draw-category')).toBeFocused();
  await page.keyboard.type('Medical');
  await tabTo(page, '.draw-form .button:not(.button--secondary)');
  await page.keyboard.press('Enter');
  await expect(status).toContainText('Added a redaction as Medical information, accepted.');
  await expect(page.locator('#draw-toggle')).toBeFocused();

  const list = await (await page.request.get(`/api/v1/documents/${documentId}/suggestions`)).json();
  const manual = list.suggestions.filter((s: { source: string }) => s.source === 'Manual');
  expect(manual.map((s: { category: string }) => s.category).sort()).toEqual([
    'MEDICAL',
    'PERSON_NAME',
    'PERSON_NAME',
  ]);
});

test('a mouse user can redact text selected in the extracted text', async ({ page }) => {
  const requestId = await createRequest(page);
  const documentId = await uploadSample(page, requestId);
  await page.goto(`/documents/${documentId}`);
  await expect(page.getByRole('listbox')).toBeVisible();

  // Select the first occurrence of the name in the text view.
  const line = page.locator('.text-lines p', { hasText: sampleName }).first();
  await line.evaluate((p, name) => {
    const walker = document.createTreeWalker(p, NodeFilter.SHOW_TEXT);
    for (let node = walker.nextNode(); node; node = walker.nextNode()) {
      const at = node.textContent!.indexOf(name);
      if (at >= 0) {
        const range = document.createRange();
        range.setStart(node, at);
        range.setEnd(node, at + name.length);
        document.getSelection()!.removeAllRanges();
        document.getSelection()!.addRange(range);
        return;
      }
    }
    throw new Error('name not found in one text node');
  }, sampleName);

  await page.getByRole('button', { name: 'Use the selected text' }).click();
  await expect(page.locator('.manual-match-list input')).toHaveCount(2);
  await expect(page.locator('.manual-match-list input:checked')).toHaveCount(1);
  await page.getByLabel('Category').first().selectOption('PERSON_NAME');
  await page.getByRole('button', { name: 'Redact the selected match' }).click();
  await expect(page.locator('app-document-view > .confirmation')).toContainText(
    'Added a redaction',
  );

  // The new redaction is in the list and can be removed again.
  await page.getByRole('button', { name: 'Remove this redaction' }).click();
  await expect(page.locator('app-document-view > .confirmation')).toContainText(
    'the redaction you added',
  );
});
