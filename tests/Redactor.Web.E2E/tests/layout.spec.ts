import { expect, Page, test } from '@playwright/test';
import { createRequest, staff, supervisor, uploadSample } from './helpers';

/**
 * True when the page itself does not scroll sideways (wide tables may scroll in their own region).
 * On failure, the message lists the elements that stick out.
 */
async function fitsWidth(page: Page): Promise<true | string[]> {
  return page.evaluate(() => {
    const width = document.documentElement.clientWidth;
    if (document.documentElement.scrollWidth <= width + 1) {
      return true;
    }
    return [...document.querySelectorAll<HTMLElement>('body *')]
      .filter((el) => el.getBoundingClientRect().right > width + 1)
      .filter((el) => !el.closest('.table-scroll'))
      .slice(0, 10)
      .map(
        (el) =>
          `${el.tagName.toLowerCase()}${el.id ? '#' + el.id : ''}.${[...el.classList].join('.')} → ${Math.round(el.getBoundingClientRect().right)}px`,
      );
  });
}

test.describe('reflow and zoom (WCAG 1.4.10, 1.4.4)', () => {
  test.use({ storageState: staff.storageState });

  // 320 CSS pixels wide is 1280 px at 400% zoom; 640 x 400 is 1280 x 800 at 200%.
  for (const viewport of [
    { width: 320, height: 640 },
    { width: 640, height: 400 },
  ]) {
    test(`the review screen reflows at ${viewport.width} px`, async ({ page }) => {
      const requestId = await createRequest(page);
      const documentId = await uploadSample(page, requestId);
      await page.setViewportSize(viewport);

      await page.goto('/requests');
      await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
      expect(await fitsWidth(page), 'request list').toBe(true);

      await page.goto(`/documents/${documentId}`);
      await expect(page.getByRole('listbox')).toBeVisible();
      expect(await fitsWidth(page), 'review, text view').toBe(true);

      await page.getByLabel('Page images').check();
      await expect(page.locator('canvas')).toBeVisible();
      expect(await fitsWidth(page), 'review, page view').toBe(true);
      const canvas = await page.locator('canvas').boundingBox();
      expect(canvas!.width).toBeLessThanOrEqual(viewport.width);

      await page.getByRole('button', { name: 'Draw a redaction box' }).click();
      await expect(page.locator('#draft-box')).toBeFocused();
      expect(await fitsWidth(page), 'review, drawing').toBe(true);
    });
  }
});

test.describe('reflow of the supervisor pages', () => {
  test.use({ storageState: supervisor.storageState, viewport: { width: 320, height: 640 } });

  test('the holiday calendar and audit log reflow at 320 px', async ({ page }) => {
    await page.goto('/holidays');
    await expect(page.locator('tbody tr').first()).toBeVisible();
    expect(await fitsWidth(page), 'holidays').toBe(true);

    await page.goto('/audit');
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
    expect(await fitsWidth(page), 'audit log').toBe(true);
  });
});

test.describe('forced colors (Windows high contrast)', () => {
  test.use({ storageState: staff.storageState });

  test('marks keep an outline, a label and a visible selection', async ({ page }, testInfo) => {
    const requestId = await createRequest(page);
    const documentId = await uploadSample(page, requestId);
    await page.emulateMedia({ forcedColors: 'active' });
    await page.goto(`/documents/${documentId}`);
    await page.getByRole('option').first().click();
    await page.getByLabel('Page images').check();
    const box = page.locator('.overlay-box--selected').first();
    await expect(box).toBeVisible();

    const style = await box.evaluate((el) => {
      const s = getComputedStyle(el);
      return { outline: s.outlineStyle, width: s.outlineWidth, image: s.backgroundImage };
    });
    expect(style.outline).not.toBe('none');
    expect(parseFloat(style.width)).toBeGreaterThanOrEqual(3);
    await expect(page.locator('.overlay-label').first()).toBeVisible();
    await expect(page.locator('.overlay-label').first()).toHaveText(/\d+ \S+.* [?✓✗]/);

    await testInfo.attach('forced-colors-page-view', {
      body: await page.locator('.page-stage').screenshot(),
      contentType: 'image/png',
    });
    testInfo.annotations.push({
      type: 'pattern fill under forced colors',
      description: style.image,
    });
  });
});
