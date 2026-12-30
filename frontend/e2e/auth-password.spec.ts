import { test, expect } from '@playwright/test';
import { AuthPageHelper } from './helpers/auth-helpers';

test.describe('C. PASSWORD VALIDATION SUITE', () => {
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
  const validPasswordCases = [
    {
      id: 'AUTH-AUTO-PASSWORD-01',
      title: 'Mật khẩu hợp lệ đầy đủ 5 tiêu chí (Abc@12345)',
      password: 'Password@12345',
    },
    {
      id: 'AUTH-AUTO-PASSWORD-02',
      title: 'Mật khẩu đúng độ dài tối thiểu 8 ký tự (Abc@1234)',
      password: 'Abc@1234',
    },
    {
      id: 'AUTH-AUTO-PASSWORD-04',
      title: 'Mật khẩu độ dài lớn (64 ký tự hợp lệ)',
      password: 'Aa1!'.repeat(16),
    },
  ];

  for (const tc of validPasswordCases) {
    test(`${tc.id}: ${tc.title}`, async ({ page }) => {
      await helper.gotoRegister();
      await helper.prefillValidRegisterFormExcept('password');
      await helper.registerPasswordInput.fill(tc.password);
      await helper.registerConfirmPasswordInput.fill(tc.password);

      const passError = helper.getFieldError(helper.registerPasswordInput);
      await expect(passError).not.toBeVisible();

      // Submit form
      await helper.registerSubmitButton.click();

      // Mật khẩu không hiển thị lỗi validation
      await expect(passError).not.toBeVisible();
    });
  }

  // ================= INVALID CASES =================
  const invalidPasswordCases = [
    {
      id: 'AUTH-AUTO-PASSWORD-03',
      title: 'Ngắn hơn giới hạn tối thiểu (7 ký tự: Abc@123)',
      password: 'Abc@123',
      expectedError: 'Mật khẩu cần ít nhất 8 ký tự, gồm chữ hoa, chữ thường, số và ký tự đặc biệt.',
    },
    {
      id: 'AUTH-AUTO-PASSWORD-05',
      title: 'Thiếu chữ hoa (abc@12345)',
      password: 'abc@12345',
      expectedError: 'Mật khẩu cần ít nhất 8 ký tự, gồm chữ hoa, chữ thường, số và ký tự đặc biệt.',
    },
    {
      id: 'AUTH-AUTO-PASSWORD-06',
      title: 'Thiếu chữ thường (ABC@12345)',
      password: 'ABC@12345',
      expectedError: 'Mật khẩu cần ít nhất 8 ký tự, gồm chữ hoa, chữ thường, số và ký tự đặc biệt.',
    },
    {
      id: 'AUTH-AUTO-PASSWORD-07',
      title: 'Thiếu chữ số (Abc@defgh)',
      password: 'Abc@defgh',
      expectedError: 'Mật khẩu cần ít nhất 8 ký tự, gồm chữ hoa, chữ thường, số và ký tự đặc biệt.',
    },
    {
      id: 'AUTH-AUTO-PASSWORD-08',
      title: 'Thiếu ký tự đặc biệt (Abc123456)',
      password: 'Abc123456',
      expectedError: 'Mật khẩu cần ít nhất 8 ký tự, gồm chữ hoa, chữ thường, số và ký tự đặc biệt.',
    },
    {
      id: 'AUTH-AUTO-PASSWORD-10',
      title: 'Chỉ chứa khoảng trắng (8 spaces)',
      password: '        ',
      expectedError: 'Mật khẩu cần ít nhất 8 ký tự, gồm chữ hoa, chữ thường, số và ký tự đặc biệt.',
    },
  ];

  for (const tc of invalidPasswordCases) {
    test(`${tc.id}: ${tc.title}`, async ({ page }) => {
      await helper.gotoRegister();
      await helper.prefillValidRegisterFormExcept('password');
      await helper.registerPasswordInput.fill(tc.password);
      await helper.registerConfirmPasswordInput.fill(tc.password);

      await helper.registerSubmitButton.click();

      // Form không được chuyển trang
      await expect(page.getByRole('heading', { name: 'Tạo tài khoản mới' })).toBeVisible();

      // Hiển thị lỗi validation
      const passError = helper.getFieldError(helper.registerPasswordInput);
      await expect(passError).toBeVisible();
      await expect(passError).toHaveText(tc.expectedError);
    });
  }

  // ================= UNICODE & REALTIME CHECKLIST =================
  test('AUTH-AUTO-PASSWORD-11: Mật khẩu có ký tự Unicode (MậtKhẩu@123)', async ({ page }) => {
    await helper.gotoRegister();
    await helper.prefillValidRegisterFormExcept('password');
    await helper.registerPasswordInput.fill('MậtKhẩu@123');
    await helper.registerConfirmPasswordInput.fill('MậtKhẩu@123');

    // MậtKhẩu@123 thỏa: >= 8 ký tự, hoa (M, K), thường (ật, hẩu), số (123), đặc biệt (@)
    const passError = helper.getFieldError(helper.registerPasswordInput);
    await expect(passError).not.toBeVisible();

    await helper.registerSubmitButton.click();
    await expect(passError).not.toBeVisible();
  });

  test('AUTH-AUTO-PASSWORD-12: Kiểm tra realtime Checklist và thanh sức mạnh mật khẩu', async ({ page }) => {
    await helper.gotoRegister();
    await helper.registerPasswordInput.fill('Abc');

    const ruleLength = page.locator('.password-rules span', { hasText: 'Tối thiểu 8 ký tự' });
    const ruleUpper = page.locator('.password-rules span', { hasText: 'Có chữ hoa' });
    const ruleLower = page.locator('.password-rules span', { hasText: 'Có chữ thường' });
    const ruleDigit = page.locator('.password-rules span', { hasText: 'Có chữ số' });
    const ruleSpecial = page.locator('.password-rules span', { hasText: 'Có ký tự đặc biệt' });

    // "Abc": Có hoa, có thường; thiếu độ dài, số, ký tự đặc biệt
    await expect(ruleUpper).toHaveClass(/ok/);
    await expect(ruleLower).toHaveClass(/ok/);
    await expect(ruleLength).not.toHaveClass(/ok/);
    await expect(ruleDigit).not.toHaveClass(/ok/);
    await expect(ruleSpecial).not.toHaveClass(/ok/);

    // Gõ thêm số và ký tự đặc biệt: "Abc@1234" -> Đủ cả 5
    await helper.registerPasswordInput.fill('Abc@1234');
    await expect(ruleLength).toHaveClass(/ok/);
    await expect(ruleUpper).toHaveClass(/ok/);
    await expect(ruleLower).toHaveClass(/ok/);
    await expect(ruleDigit).toHaveClass(/ok/);
    await expect(ruleSpecial).toHaveClass(/ok/);
  });

  // ================= LOGIN FORM PASSWORD VALIDATION =================
  test('AUTH-AUTO-PASSWORD-13: Đăng nhập với mật khẩu ngắn hơn 8 ký tự (1234567)', async ({ page }) => {
    await helper.gotoLogin();
    await helper.loginEmailInput.fill('user@example.com');
    await helper.loginPasswordInput.fill('1234567');

    await helper.loginSubmitButton.click();

    const passError = helper.getFieldError(helper.loginPasswordInput);
    await expect(passError).toBeVisible();
    await expect(passError).toHaveText('Mật khẩu cần ít nhất 8 ký tự.');
  });

  test('AUTH-AUTO-PASSWORD-14: Đăng nhập với mật khẩu để rỗng', async ({ page }) => {
    await helper.gotoLogin();
    await helper.loginEmailInput.fill('user@example.com');
    await helper.loginPasswordInput.fill('');

    await helper.loginSubmitButton.click();

    const passError = helper.getFieldError(helper.loginPasswordInput);
    await expect(passError).toBeVisible();
    await expect(passError).toHaveText('Mật khẩu cần ít nhất 8 ký tự.');
  });
});
