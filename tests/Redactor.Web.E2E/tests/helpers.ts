import AxeBuilder from '@axe-core/playwright';
import { APIRequestContext, BrowserContext, expect, Page } from '@playwright/test';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';

export interface User {
  role: 'Staff' | 'Supervisor';
  email: string;
  password: string;
  passwordVariable: string;
  storageState: string;
}

export const staff: User = {
  role: 'Staff',
  email: 'staff@demo.test',
  password: process.env.E2E_STAFF_PASSWORD ?? '',
  passwordVariable: 'E2E_STAFF_PASSWORD',
  storageState: '.auth/staff.json',
};

export const supervisor: User = {
  role: 'Supervisor',
  email: 'supervisor@demo.test',
  password: process.env.E2E_SUPERVISOR_PASSWORD ?? '',
  passwordVariable: 'E2E_SUPERVISOR_PASSWORD',
  storageState: '.auth/supervisor.json',
};

/** A synthetic document with a name the rules cannot find, twice: "Hana Kowalski-Nakamura". */
export const samplePdf = join(__dirname, '../../../data/synthetic/dev/dev-010.pdf');
export const sampleName = 'Hana Kowalski-Nakamura';

/** WCAG 2.0 and 2.1, levels A and AA: the project's target. */
const wcagTags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'];

/** Runs axe on the page as it is now and fails with a readable list of any violations. */
export async function expectNoAxeViolations(page: Page, label: string): Promise<void> {
  const results = await new AxeBuilder({ page }).withTags(wcagTags).analyze();
  const summary = results.violations.map(
    (v) =>
      `${v.id} (${v.impact}): ${v.help}\n  ${v.nodes.map((n) => n.target.join(' ')).join('\n  ')}`,
  );
  expect(summary, `axe violations on ${label}`).toEqual([]);
}

/** Mutating API calls need the antiforgery token from the XSRF-TOKEN cookie. */
async function xsrf(
  context: BrowserContext,
  request: APIRequestContext,
): Promise<Record<string, string>> {
  let token = (await context.cookies()).find((c) => c.name === 'XSRF-TOKEN')?.value;
  if (!token) {
    await request.get('/api/v1/auth/antiforgery');
    token = (await context.cookies()).find((c) => c.name === 'XSRF-TOKEN')?.value;
  }
  return { 'X-XSRF-TOKEN': decodeURIComponent(token ?? '') };
}

/** A received date safely in the past in the agency time zone, whatever the runner's zone. */
function yesterday(): string {
  return new Date(Date.now() - 36 * 3600_000).toISOString().slice(0, 10);
}

export async function createRequest(page: Page): Promise<number> {
  const response = await page.request.post('/api/v1/requests', {
    headers: await xsrf(page.context(), page.request),
    data: { description: `E2E check ${Date.now()}`, receivedDate: yesterday() },
  });
  expect(response.status(), await response.text()).toBe(201);
  return (await response.json()).id;
}

/** Uploads the sample PDF and waits until it is ready for review. Returns the document id. */
export async function uploadSample(page: Page, requestId: number): Promise<number> {
  const response = await page.request.post(`/api/v1/requests/${requestId}/documents`, {
    headers: await xsrf(page.context(), page.request),
    multipart: {
      file: { name: 'dev-010.pdf', mimeType: 'application/pdf', buffer: readFileSync(samplePdf) },
    },
  });
  expect(response.status()).toBe(201);
  const id: number = (await response.json()).id;
  await expect
    .poll(async () => (await (await page.request.get(`/api/v1/documents/${id}`)).json()).status, {
      timeout: 30_000,
    })
    .toBe('ReadyForReview');
  return id;
}

/** Presses Tab until the element is focused, so a test fails if it cannot be reached by keyboard. */
export async function tabTo(page: Page, selector: string, maxPresses = 60): Promise<void> {
  const target = page.locator(selector);
  for (let i = 0; i < maxPresses; i++) {
    if (await target.evaluate((el) => el === document.activeElement).catch(() => false)) {
      return;
    }
    await page.keyboard.press('Tab');
  }
  throw new Error(`${selector} was not reached with ${maxPresses} Tab presses`);
}

/**
 * Decides every suggestion through the API: accepted, except phone numbers and emails, which are
 * rejected (offices' own numbers, ADR 0008). Leaves nothing pending, so the review can be submitted.
 */
export async function decideAll(page: Page, documentId: number): Promise<void> {
  const list = await (await page.request.get(`/api/v1/documents/${documentId}/suggestions`)).json();
  for (const s of list.suggestions as { id: number; category: string; rowVersion: string }[]) {
    const status = s.category === 'PHONE' || s.category === 'EMAIL' ? 'Rejected' : 'Accepted';
    const response = await page.request.patch(`/api/v1/suggestions/${s.id}`, {
      headers: await xsrf(page.context(), page.request),
      data: { status, rowVersion: s.rowVersion },
    });
    expect(response.status(), await response.text()).toBe(200);
  }
}
