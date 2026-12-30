import { test, expect } from '@playwright/test';
import { AuthPageHelper } from './helpers/auth-helpers';

test.describe('E. DEFENSIVE SECURITY & SQL SYNTAX RESILIENCE SUITE', () => {
  let helper: AuthPageHelper;
  const pageErrors: Error[] = [];

  test.beforeEach(async ({ page }) => {
    helper = new AuthPageHelper(page);
    pageErrors.length = 0;
    page.on('pageerror', (err) => pageErrors.push(err));
  });

  test.afterEach(async () => {
    expect(pageErrors, 'Không phát sinh lỗi JS runtime khi xử lý ký tự cú pháp SQL').toEqual([]);
  });

  test('AUTH-SEC-SQLI-01: Kiểm tra ô Email form Đăng nhập với chuỗi cú pháp SQL ("\' OR \'1\'=\'1")', async ({ page }) => {
    await helper.gotoLogin();

    // Fill SQL syntax into email
    await helper.loginEmailInput.fill("' OR '1'='1");
    await helper.loginPasswordInput.fill('AnyPassword@123');

    await helper.loginSubmitButton.click();

    // Verify HTML5 validation or format validation blocks the invalid email syntax
    const validity = await helper.getHtml5Validity(helper.loginEmailInput);
    if (!validity.valid) {
      expect(validity.valid).toBe(false);
    } else {
      const emailError = helper.getFieldError(helper.loginEmailInput);
      await expect(emailError).toBeVisible();
      await expect(emailError).toHaveText('Email chưa đúng định dạng.');
    }

    // Verify user is NOT logged in and remains on /login
    await expect(page).toHaveURL(/\/login/);
    await expect(page.getByRole('heading', { name: 'Đăng nhập tài khoản' })).toBeVisible();
  });

  test('AUTH-SEC-SQLI-02: Kiểm tra ô Mật khẩu form Đăng nhập với chuỗi cú pháp SQL ("\' OR 1=1 --")', async ({ page }) => {
    await helper.gotoLogin();

    // Use a syntactically valid email to reach password processing
    await helper.loginEmailInput.fill('bidder1@bienso.vn');
    await helper.loginPasswordInput.fill("' OR 1=1 --");

    // Listen for the /auth/login network response to verify safe handling (HTTP 401 instead of 500)
    const loginResponsePromise = page.waitForResponse(
      (resp) => resp.url().includes('/auth/login') && resp.request().method() === 'POST'
    );

    await helper.loginSubmitButton.click();
    const loginResponse = await loginResponsePromise;

    // Backend must return 401 Unauthorized, never 500 Internal Server Error (SQL Exception)
    expect(loginResponse.status()).toBe(401);
    const body = await loginResponse.json();
    expect(body.code).toBe('InvalidCredentials');

    // Verify toast notification informs user of invalid credentials safely
    await expect(helper.toastItem).toBeVisible();
    await expect(helper.toastItem).toContainText(/Email hoặc mật khẩu không chính xác/i);

    // Verify no unauthorized session created
    await expect(page).toHaveURL(/\/login/);
  });

  test('AUTH-SEC-SQLI-03: Kiểm tra định dạng email chứa ký tự SQL ("admin\'--@bienso.vn")', async ({ page }) => {
    await helper.gotoLogin();

    // This string contains '@' and satisfies email format checks to reach EF Core query
    await helper.loginEmailInput.fill("admin'--@bienso.vn");
    await helper.loginPasswordInput.fill('Password@123');

    const loginResponsePromise = page.waitForResponse(
      (resp) => resp.url().includes('/auth/login') && resp.request().method() === 'POST'
    );

    await helper.loginSubmitButton.click();
    const loginResponse = await loginResponsePromise;

    // Database parameterized query treats the string as literal, returns 401
    expect(loginResponse.status()).toBe(401);
    expect(loginResponse.status()).not.toBe(500);

    await expect(page).toHaveURL(/\/login/);
  });

  test('AUTH-SEC-SQLI-04: Kiểm tra ô Số điện thoại form Đăng ký với chuỗi SQL ("0901234567\'; DROP TABLE--")', async ({ page }) => {
    await helper.gotoRegister();
    await helper.prefillValidRegisterFormExcept('phone');

    // Input phone with SQL statement injection attempt
    await helper.registerPhoneInput.fill("0901234567'; DROP TABLE--");

    await helper.registerSubmitButton.click();

    // Client-side regex catches invalid characters and rejects immediately
    const phoneError = helper.getFieldError(helper.registerPhoneInput);
    await expect(phoneError).toBeVisible();
    await expect(phoneError).toHaveText('Số điện thoại Việt Nam chưa hợp lệ.');

    // Form remains on Step 1, never sent to server
    await expect(page.getByRole('heading', { name: 'Tạo tài khoản mới' })).toBeVisible();
  });
});
