import { test, expect } from '@playwright/test';
import { AuthPageHelper } from './helpers/auth-helpers';

test.describe('B. PHONE NUMBER VALIDATION SUITE', () => {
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
  const validPhoneCases = [
    {
      id: 'AUTH-AUTO-PHONE-01',
      title: 'Số điện thoại hợp lệ chuẩn 10 chữ số bắt đầu bằng 0 (0901234567)',
      phone: '0901234567',
    },
    {
      id: 'AUTH-AUTO-PHONE-02',
      title: 'Số điện thoại hợp lệ đầu số quốc tế +84 (+84901234567)',
      phone: '+84901234567',
    },
    {
      id: 'AUTH-AUTO-PHONE-03',
      title: 'Số điện thoại hợp lệ đầu số 84 (84901234567)',
      phone: '84901234567',
    },
    {
      id: 'AUTH-AUTO-PHONE-04',
      title: 'Số điện thoại có khoảng trắng phân tách hợp lệ (0901 234 567)',
      phone: '0901 234 567',
    },
    {
      id: 'AUTH-AUTO-PHONE-05',
      title: 'Số điện thoại có dấu chấm phân tách hợp lệ (0901.234.567)',
      phone: '0901.234.567',
    },
  ];

  for (const tc of validPhoneCases) {
    test(`${tc.id}: ${tc.title}`, async ({ page }) => {
      await helper.gotoRegister();
      await helper.prefillValidRegisterFormExcept('phone');
      // Dùng số ngẫu nhiên cuối để tránh trùng số thực tế
      const randomPhone = tc.phone.replace(/\d{4}$/, `${Math.floor(1000 + Math.random() * 9000)}`);
      await helper.registerPhoneInput.fill(randomPhone);

      const phoneError = helper.getFieldError(helper.registerPhoneInput);
      await expect(phoneError).not.toBeVisible();

      // Submit form
      await helper.registerSubmitButton.click();

      // Kiểm tra ô điện thoại không có thông báo lỗi định dạng
      await expect(phoneError).not.toBeVisible();
    });
  }

  // ================= INVALID CASES =================
  const invalidPhoneCases = [
    {
      id: 'AUTH-AUTO-PHONE-06',
      title: 'Số điện thoại để rỗng',
      phone: '',
      expectedError: 'Số điện thoại Việt Nam chưa hợp lệ.',
    },
    {
      id: 'AUTH-AUTO-PHONE-07',
      title: 'Thiếu số (ít hơn 9 chữ số: 09012345)',
      phone: '09012345',
      expectedError: 'Số điện thoại Việt Nam chưa hợp lệ.',
    },
    {
      id: 'AUTH-AUTO-PHONE-08',
      title: 'Thừa số (vượt quá 11 chữ số: 09012345678912)',
      phone: '09012345678912',
      expectedError: 'Số điện thoại Việt Nam chưa hợp lệ.',
    },
    {
      id: 'AUTH-AUTO-PHONE-09',
      title: 'Chứa chữ cái (0901234abc)',
      phone: '0901234abc',
      expectedError: 'Số điện thoại Việt Nam chưa hợp lệ.',
    },
    {
      id: 'AUTH-AUTO-PHONE-10',
      title: 'Chứa ký tự đặc biệt không được phép (0901#234!56)',
      phone: '0901#234!56',
      expectedError: 'Số điện thoại Việt Nam chưa hợp lệ.',
    },
    {
      id: 'AUTH-AUTO-PHONE-11',
      title: 'Đầu số không hợp lệ (không bắt đầu bằng 0, 84 hoặc +84: 1234567890)',
      phone: '1234567890',
      expectedError: 'Số điện thoại Việt Nam chưa hợp lệ.',
    },
  ];

  for (const tc of invalidPhoneCases) {
    test(`${tc.id}: ${tc.title}`, async ({ page }) => {
      await helper.gotoRegister();
      await helper.prefillValidRegisterFormExcept('phone');
      await helper.registerPhoneInput.fill(tc.phone);

      await helper.registerSubmitButton.click();

      // Form không được chuyển trang
      await expect(page.getByRole('heading', { name: 'Tạo tài khoản mới' })).toBeVisible();

      // Hiển thị đúng lỗi validation
      const phoneError = helper.getFieldError(helper.registerPhoneInput);
      await expect(phoneError).toBeVisible();
      await expect(phoneError).toHaveText(tc.expectedError);
    });
  }

  // ================= DUPLICATE PHONE NUMBER =================
  test('AUTH-AUTO-PHONE-12: Số điện thoại đã tồn tại trong hệ thống (0900000002)', async ({ page }) => {
    await helper.gotoRegister();
    await helper.registerFullNameInput.fill('Người dùng test trùng số');
    await helper.registerEmailInput.fill(`unique_user_${Date.now()}@example.com`);
    await helper.registerPhoneInput.fill('0900000002'); // Seed bidder1 phone
    await helper.registerPasswordInput.fill('Password@123');
    await helper.registerConfirmPasswordInput.fill('Password@123');
    await helper.registerTermsCheckbox.setChecked(true);

    await helper.registerSubmitButton.click();

    // Expect system toast error: "Số điện thoại đã được sử dụng."
    await expect(helper.toastItem).toBeVisible({ timeout: 10000 });
    await expect(helper.toastItem).toContainText(/Số điện thoại đã được sử dụng/i);
    // Form remains on Step 1
    await expect(page.getByRole('heading', { name: 'Tạo tài khoản mới' })).toBeVisible();
  });

  // ================= LOGIN FORM PHONE OTP TAB =================
  test('AUTH-AUTO-PHONE-13: Tab OTP điện thoại đăng nhập với số không hợp lệ', async ({ page }) => {
    await helper.gotoLogin();
    await helper.loginTabPhone.click();

    await helper.loginPhoneInput.fill('090abc123');
    await helper.loginSendOtpButton.click();

    const phoneError = helper.getFieldError(helper.loginPhoneInput);
    await expect(phoneError).toBeVisible();
    await expect(phoneError).toHaveText('Số điện thoại Việt Nam chưa hợp lệ.');
  });

  test('AUTH-AUTO-PHONE-14: Tab OTP điện thoại đăng nhập khi số điện thoại rỗng', async ({ page }) => {
    await helper.gotoLogin();
    await helper.loginTabPhone.click();

    await helper.loginPhoneInput.fill('');
    // Nút GỬI MÃ OTP phải bị disabled khi rỗng
    await expect(helper.loginSendOtpButton).toBeDisabled();
  });
});
