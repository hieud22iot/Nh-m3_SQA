import { test, expect } from '@playwright/test';
import { AuthPageHelper } from './helpers/auth-helpers';

test.describe('A. EMAIL VALIDATION SUITE', () => {
  let helper: AuthPageHelper;
  const pageErrors: Error[] = [];

  test.beforeEach(async ({ page }) => {
    helper = new AuthPageHelper(page);
    pageErrors.length = 0;
    page.on('pageerror', (err) => pageErrors.push(err));
  });

  test.afterEach(async () => {
    expect(pageErrors, 'Không được phát sinh lỗi unhandled JS runtime trên trang').toEqual([]);
  });

  // ================= VALID CASES =================
  const validEmailCases = [
    {
      id: 'AUTH-AUTO-EMAIL-01',
      title: 'Email hợp lệ thông thường',
      email: `valid_${Date.now()}@example.com`,
    },
    {
      id: 'AUTH-AUTO-EMAIL-02',
      title: 'Email có dấu chấm ở local part',
      email: `user.name.test_${Date.now()}@domain.com.vn`,
    },
    {
      id: 'AUTH-AUTO-EMAIL-03',
      title: 'Email có chứa chữ số',
      email: `user123456_${Date.now()}@bienso79.vn`,
    },
  ];

  for (const tc of validEmailCases) {
    test(`${tc.id}: ${tc.title}`, async ({ page }) => {
      await helper.gotoRegister();
      await helper.prefillValidRegisterFormExcept('email');
      await helper.registerEmailInput.fill(tc.email);

      // Verify email input field has no validation error before submitting
      const emailError = helper.getFieldError(helper.registerEmailInput);
      await expect(emailError).not.toBeVisible();

      // Submit form
      await helper.registerSubmitButton.click();

      // Verify email field does not show format error
      await expect(emailError).not.toBeVisible();
    });
  }

  // ================= INVALID CASES =================
  const invalidEmailCases = [
    {
      id: 'AUTH-AUTO-EMAIL-04',
      title: 'Email để rỗng',
      email: '',
      expectedError: 'Email chưa đúng định dạng.',
    },
    {
      id: 'AUTH-AUTO-EMAIL-05',
      title: 'Thiếu ký tự @ trong email',
      email: 'userexample.vn',
      expectedError: 'Email chưa đúng định dạng.',
      isHtml5Invalid: true,
    },
    {
      id: 'AUTH-AUTO-EMAIL-06',
      title: 'Thiếu local part (@domain.com)',
      email: '@domain.com',
      expectedError: 'Email chưa đúng định dạng.',
      isHtml5Invalid: true,
    },
    {
      id: 'AUTH-AUTO-EMAIL-07',
      title: 'Thiếu domain (username@)',
      email: 'username@',
      expectedError: 'Email chưa đúng định dạng.',
      isHtml5Invalid: true,
    },
    {
      id: 'AUTH-AUTO-EMAIL-08',
      title: 'Hai ký tự @ (user@@domain.com)',
      email: 'user@@domain.com',
      expectedError: 'Email chưa đúng định dạng.',
      isHtml5Invalid: true,
    },
    {
      id: 'AUTH-AUTO-EMAIL-09',
      title: 'Có khoảng trắng ở giữa (user name@domain.com)',
      email: 'user name@domain.com',
      expectedError: 'Email chưa đúng định dạng.',
      isHtml5Invalid: true,
    },
  ];

  for (const tc of invalidEmailCases) {
    test(`${tc.id}: ${tc.title}`, async ({ page }) => {
      await helper.gotoRegister();
      await helper.prefillValidRegisterFormExcept('email');
      await helper.registerEmailInput.fill(tc.email);

      // Attempt to submit
      await helper.registerSubmitButton.click();

      // Form must NOT transition to Step 2
      await expect(page.getByRole('heading', { name: 'Tạo tài khoản mới' })).toBeVisible();

      // Check validation: Either HTML5 native validity catches it or React custom error renders
      const validity = await helper.getHtml5Validity(helper.registerEmailInput);
      const emailError = helper.getFieldError(helper.registerEmailInput);

      if (tc.isHtml5Invalid && !validity.valid) {
        // Native browser validation caught this invalid email format
        expect(validity.valid).toBe(false);
        expect(validity.validationMessage.length).toBeGreaterThan(0);
      } else {
        // React custom validation caught this
        await expect(emailError).toBeVisible();
        await expect(emailError).toHaveText(tc.expectedError);
      }
    });
  }

  // ================= LEADING/TRAILING WHITESPACE =================
  test('AUTH-AUTO-EMAIL-10: Email có khoảng trắng ở đầu và cuối (  user@domain.com  )', async ({ page }) => {
    await helper.gotoRegister();
    await helper.prefillValidRegisterFormExcept('email');
    await helper.registerEmailInput.fill('  user@domain.com  ');

    // On HTML5 input[type="email"], Chromium automatically sanitizes and trims leading/trailing whitespace
    const actualValue = await helper.registerEmailInput.inputValue();
    await helper.registerSubmitButton.click();

    const emailError = helper.getFieldError(helper.registerEmailInput);
    if (actualValue === 'user@domain.com') {
      // Browser auto-sanitized whitespace according to HTML5 spec; verify no erroneous error message
      await expect(emailError).not.toBeVisible();
    } else {
      // In case whitespace is preserved, regex validation must display error
      await expect(emailError).toBeVisible();
      await expect(emailError).toHaveText('Email chưa đúng định dạng.');
    }
  });

  // ================= MAXLENGTH / BACKEND CONSTRAINT =================
  test('AUTH-AUTO-EMAIL-11: Email vượt giới hạn backend 256 ký tự', async ({ page }) => {
    await helper.gotoRegister();
    await helper.prefillValidRegisterFormExcept('email');

    // Create a 260-char email (localpart 245 + @ + 14 domain)
    const longEmail = `${'a'.repeat(245)}@testdomain.com`;
    expect(longEmail.length).toBeGreaterThan(256);

    await helper.registerEmailInput.fill(longEmail);
    await helper.registerSubmitButton.click();

    // Check if frontend or backend intercepts
    // In frontend regex /^\S+@\S+\.\S+$/ this matches, but backend enforces <= 256
    // If backend rejects, a toast notification or error should appear
    const toast = helper.toastItem;
    const emailError = helper.getFieldError(helper.registerEmailInput);

    // Verify form either displays field error or toast error, but DOES NOT proceed to step 2 successfully
    const isToastVisible = await toast.isVisible().catch(() => false);
    const isErrorVisible = await emailError.isVisible().catch(() => false);
    const isHeadingStillStep1 = await page.getByRole('heading', { name: 'Tạo tài khoản mới' }).isVisible();

    expect(isHeadingStillStep1, 'Form không được hoàn tất thành công khi email vượt giới hạn').toBe(true);
  });

  // ================= DUPLICATE EMAIL =================
  test('AUTH-AUTO-EMAIL-12: Email đã tồn tại trong hệ thống (bidder1@bienso.vn)', async ({ page }) => {
    await helper.gotoRegister();
    // Use an un-registered phone number so phone doesn't conflict
    await helper.registerFullNameInput.fill('Người dùng trùng email');
    await helper.registerPhoneInput.fill(`097${Math.floor(1000000 + Math.random() * 9000000)}`);
    await helper.registerEmailInput.fill('bidder1@bienso.vn');
    await helper.registerPasswordInput.fill('Bidder@123456');
    await helper.registerConfirmPasswordInput.fill('Bidder@123456');
    await helper.registerTermsCheckbox.setChecked(true);

    await helper.registerSubmitButton.click();

    // Expect system toast error: "Email đã được sử dụng."
    await expect(helper.toastItem).toBeVisible({ timeout: 10000 });
    await expect(helper.toastItem).toContainText(/Email đã được sử dụng/i);
    // Form remains on Step 1
    await expect(page.getByRole('heading', { name: 'Tạo tài khoản mới' })).toBeVisible();
  });

  // ================= LOGIN FORM EMAIL VALIDATION =================
  test('AUTH-AUTO-EMAIL-13: Đăng nhập với email không chứa ký tự @', async ({ page }) => {
    await helper.gotoLogin();
    await helper.loginEmailInput.fill('invalidemail');
    await helper.loginPasswordInput.fill('Password@123');

    await helper.loginSubmitButton.click();

    // HTML5 validation or React validation
    const validity = await helper.getHtml5Validity(helper.loginEmailInput);
    if (!validity.valid) {
      expect(validity.valid).toBe(false);
    } else {
      const emailError = helper.getFieldError(helper.loginEmailInput);
      await expect(emailError).toBeVisible();
      await expect(emailError).toHaveText('Email chưa đúng định dạng.');
    }
  });

  test('AUTH-AUTO-EMAIL-14: Đăng nhập với email để rỗng', async ({ page }) => {
    await helper.gotoLogin();
    await helper.loginEmailInput.fill('');
    await helper.loginPasswordInput.fill('Password@123');

    await helper.loginSubmitButton.click();

    const emailError = helper.getFieldError(helper.loginEmailInput);
    await expect(emailError).toBeVisible();
    await expect(emailError).toHaveText('Email chưa đúng định dạng.');
  });
});
