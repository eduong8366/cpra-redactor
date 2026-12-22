import { expect, test as setup } from '@playwright/test';
import { staff, supervisor, User } from './helpers';

// Signs in through the login page once per role and keeps the cookies for the other tests.
for (const user of [staff, supervisor] satisfies User[]) {
  setup(`sign in as ${user.role}`, async ({ page }) => {
    expect(user.password, `Set ${user.passwordVariable}`).toBeTruthy();
    await page.goto('/login');
    await page.getByLabel('Email address').fill(user.email);
    await page.getByLabel('Password').fill(user.password);
    await page.getByRole('button', { name: 'Sign in' }).click();
    await expect(page.getByText(`Signed in as ${user.email}`)).toBeAttached();
    await page.context().storageState({ path: user.storageState });
  });
}
