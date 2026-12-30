import { test, expect } from '@playwright/test';
import { AuthPageHelper } from './helpers/auth-helpers';

test.describe('D. CONFIRM PASSWORD VALIDATION SUITE', () => {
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

  // ================= VALID CASE =================
  test('AUTH-AUTO-CONFIRM-01: Hai mật khẩu hoàn toàn trùng khớp', async ({ page }) => {
    await helper.gotoRegister();
    await helper.prefillValidRegisterFormExcept('confirmPassword');
    await helper.registerPasswordInput.fill('ValidPassword@123');
    await helper.registerConfirmPasswordInput.fill('ValidPassword@123');

    const confirmError = helper.getFieldError(helper.registerConfirmPasswordInput);
    await expect(confirmError).not.toBeVisible();

    await helper.registerSubmitButton.click();
    await expect(confirmError).not.toBeVisible();
  });

  // ================= INVALID CASES =================
  const invalidConfirmCases = [
    {
      id: 'AUTH-AUTO-CONFIRM-02',
      title: 'Hai mật khẩu khác nhau hoàn toàn',
      password: 'ValidPassword@123',
      confirmPassword: 'DifferentPassword@456',
      expectedError: 'Mật khẩu xác nhận không khớp.',
    },
    {
      id: 'AUTH-AUTO-CONFIRM-03',
      title: 'Phân biệt chữ hoa và chữ thường (Password@123 vs password@123)',
      password: 'Password@123',
      confirmPassword: 'password@123',
      expectedError: 'Mật khẩu xác nhận không khớp.',
    },
    {
      id: 'AUTH-AUTO-CONFIRM-04',
      title: 'Xác nhận mật khẩu để rỗng',
      password: 'Password@123',
      confirmPassword: '',
      expectedError: 'Mật khẩu xác nhận không khớp.',
    },
    {
      id: 'AUTH-AUTO-CONFIRM-05',
      title: 'Xác nhận mật khẩu có khoảng trắng đầu hoặc cuối',
      password: 'Password@123',
      confirmPassword: ' ValidPassword@123 ',
      expectedError: 'Mật khẩu xác nhận không khớp.',
    },
  ];

  for (const tc of invalidConfirmCases) {
    test(`${tc.id}: ${tc.title}`, async ({ page }) => {
      await helper.gotoRegister();
      await helper.prefillValidRegisterFormExcept('confirmPassword');
      await helper.registerPasswordInput.fill(tc.password);
      await helper.registerConfirmPasswordInput.fill(tc.confirmPassword);

      await helper.registerSubmitButton.click();

      // Form không chuyển trang
      await expect(page.getByRole('heading', { name: 'Tạo tài khoản mới' })).toBeVisible();

      // Lỗi xuất hiện chính xác ở ô Xác nhận mật khẩu
      const confirmError = helper.getFieldError(helper.registerConfirmPasswordInput);
      await expect(confirmError).toBeVisible();
      await expect(confirmError).toHaveText(tc.expectedError);
    });
  }
});
