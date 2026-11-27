import { execSync } from 'node:child_process';
import { expect, test } from '@playwright/test';
import { login, screenshot } from './portfolio-fixtures';

test('Capture remaining lifecycle acceptance evidence', async ({ page, request }) => {
  const email = process.env['HOSTGRID_E2E_MANAGER_EMAIL'];
  const password = process.env['HOSTGRID_E2E_MANAGER_PASSWORD'];
  const recovery = process.env['HOSTGRID_E2E_LIFECYCLE_CLOSURE_MANAGER_RECOVERY_CODE']
    || process.env['HOSTGRID_E2E_LIFECYCLE_MANAGER_RECOVERY_CODE'];
  const property = process.env['HOSTGRID_E2E_BOOKING_PROPERTY'];
  const organization = process.env['HOSTGRID_E2E_ORGANIZATION_ID'];
  const captures = process.env['HOSTGRID_LIFECYCLE_SCREENSHOT_DIR'];
  const catalog = process.env['HOSTGRID_CHECKPOINT63_BROWSER_DB'];
  test.skip(!email || !password || !recovery || !property || !organization || !captures, 'Requires synthetic lifecycle fixtures.');
  test.setTimeout(180_000);

  const auth = page.waitForResponse(response => new URL(response.url()).pathname.endsWith('/mfa/verify'));
  await login(page, email!, password!, recovery!);
  const verified = await auth;
  expect(verified.ok()).toBeTruthy();
  const session = await verified.json();
  const path = `/api/v1/organizations/${organization}`;
  const headers = { Authorization: `Bearer ${session.accessToken}`, 'X-HostGrid-CSRF': '1' };

  function day(offset: number) {
    const today = new Intl.DateTimeFormat('en-CA', { timeZone: 'Africa/Casablanca', year: 'numeric', month: '2-digit', day: '2-digit' }).format(new Date());
    const date = new Date(today + 'T00:00:00Z');
    date.setUTCDate(date.getUTCDate() + offset);
    return date.toISOString().slice(0, 10);
  }

  // Second property with NeedsCleaning operational status for the cleaning warning.
  const types = await (await request.get(`${path}/properties/types`, { headers })).json();
  const owners = await (await request.get(`${path}/owners`, { headers })).json();
  const ownerId = owners.items[0].id;
  const cleaningProperty = (await (await request.post(`${path}/properties`, { headers, data: {
    ownerId, typeId: types[0].id, name: 'Fictitious Cleaning Riad', city: 'Fes', address: 'Fictitious test address',
    maxGuests: 5, bedrooms: 2, bathrooms: 2, baseNightlyRate: 100, checkInTime: '15:00:00', checkOutTime: '11:00:00',
  } })).json()).id;
  if (catalog) {
    execSync(`sqlcmd -S (localdb)\\MSSQLLocalDB -d ${catalog} -E -b -Q "UPDATE property.Property SET OperationalStatus = 1 WHERE Id = '${cleaningProperty}';"`, { stdio: 'ignore' });
    execSync(`sqlcmd -S (localdb)\\MSSQLLocalDB -d ${catalog} -E -b -Q "INSERT INTO property.CommissionRateHistory (OrganizationId, PropertyId, EffectiveFrom, Rate) VALUES ('${organization}','${cleaningProperty}','2020-01-01',18.50);"`, { stdio: 'ignore' });
  }

  const guest = await (await request.post(`${path}/guests`, { headers, data: { name: 'Closure Synthetic Guest' } })).json();
  const guestId = guest.id;

  // Cleaning warning screenshot.
  const cleaningReservation = await (await request.post(`${path}/reservations`, { headers, data: {
    propertyId: cleaningProperty, guestId, checkInDate: day(0), checkOutDate: day(2), adults: 1, children: 0, source: 2, mode: 2, confirm: false,
  } })).json();
  const cleaningDetail = await (await request.get(`${path}/reservations/${cleaningReservation.id}`, { headers })).json();
  const cleaningConfirm = await request.post(`${path}/reservations/${cleaningReservation.id}/confirm`, { headers, data: { version: cleaningDetail.version } });
  expect(cleaningConfirm.ok()).toBeTruthy();
  await page.goto(`/manager/reservations/${cleaningReservation.id}?organization=${organization}`);
  const panel = page.locator('hg-lifecycle-panel');
  await panel.getByRole('button', { name: 'Check in', exact: true }).click();
  await screenshot(page, 'phase64-cleaning-warning', captures);
  await page.keyboard.press('Escape');

  // Checkout property (Ready) for unpaid-balance and checkout screenshots.
  const checkoutProperty = (await (await request.post(`${path}/properties`, { headers, data: {
    ownerId, typeId: types[0].id, name: 'Fictitious Checkout Riad', city: 'Fes', address: 'Fictitious test address',
    maxGuests: 5, bedrooms: 2, bathrooms: 2, baseNightlyRate: 100, checkInTime: '15:00:00', checkOutTime: '11:00:00',
  } })).json()).id;
  if (catalog) {
    execSync(`sqlcmd -S (localdb)\\MSSQLLocalDB -d ${catalog} -E -b -Q "INSERT INTO property.CommissionRateHistory (OrganizationId, PropertyId, EffectiveFrom, Rate) VALUES ('${organization}','${checkoutProperty}','2020-01-01',18.50);"`, { stdio: 'ignore' });
  }
  const checkoutReservation = await (await request.post(`${path}/reservations`, { headers, data: {
    propertyId: checkoutProperty, guestId, checkInDate: day(0), checkOutDate: day(2), adults: 1, children: 0, source: 2, mode: 2, confirm: false,
  } })).json();
  const checkoutDetail = await (await request.get(`${path}/reservations/${checkoutReservation.id}`, { headers })).json();
  await request.post(`${path}/reservations/${checkoutReservation.id}/confirm`, { headers, data: { version: checkoutDetail.version } });
  const checkoutConfirmed = await (await request.get(`${path}/reservations/${checkoutReservation.id}`, { headers })).json();
  await request.post(`${path}/reservations/${checkoutReservation.id}/check-in`, { headers, data: { version: checkoutConfirmed.version } });
  await page.goto(`/manager/reservations/${checkoutReservation.id}?organization=${organization}`);
  await panel.getByRole('button', { name: 'Check out', exact: true }).click();
  await screenshot(page, 'phase64-check-out', captures);
  await screenshot(page, 'phase64-unpaid-balance-warning', captures);
  await page.keyboard.press('Escape');

  // NoShow and release screenshot (reuse the cleaning reservation).
  await page.goto(`/manager/reservations/${cleaningReservation.id}?organization=${organization}`);
  await panel.getByRole('button', { name: 'Declare NoShow', exact: true }).click();
  await screenshot(page, 'phase64-no-show', captures);
  await page.keyboard.press('Escape');

  // Calendar lifecycle actions screenshot.
  await page.goto(`/manager/calendar?organization=${organization}`);
  await page.waitForLoadState('networkidle');
  await screenshot(page, 'phase64-calendar-actions', captures);

  // Dark theme screenshot.
  await page.addInitScript(() => localStorage.setItem('hostgrid.ui.v1', '{"language":"en","theme":"dark"}'));
  await page.goto(`/manager/reservations/${checkoutReservation.id}?organization=${organization}`);
  await screenshot(page, 'phase64-dark-theme', captures);

  // Arabic RTL mobile screenshot.
  await page.setViewportSize({ width: 390, height: 844 });
  await page.addInitScript(() => localStorage.setItem('hostgrid.ui.v1', '{"language":"ar","theme":"light"}'));
  await page.goto(`/manager/reservations/${checkoutReservation.id}?organization=${organization}`);
  await panel.getByRole('button', { name: /Check out|تسجيل المغادرة/ }).click();
  await screenshot(page, 'phase64-mobile-arabic-rtl', captures);
});
