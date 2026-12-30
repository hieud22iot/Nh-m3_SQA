import { Page, Locator, expect } from '@playwright/test';

export interface RegisterFormData {
  fullName?: string;
  phone?: string;
  email?: string;
  password?: string;
  confirmPassword?: string;
  acceptedTerms?: boolean;
}

export interface LoginFormData {
  email?: string;
  password?: string;
}

export class AuthPageHelper {
  constructor(public readonly page: Page) {}

  // ================= REGISTER PAGE LOCATORS =================
  get registerFullNameInput(): Locator {
    return this.page.getByPlaceholder('Nguyễn Văn A');
  }

  get registerPhoneInput(): Locator {
    return this.page.getByPlaceholder('0901 234 567');
  }

  get registerEmailInput(): Locator {
    return this.page.getByPlaceholder('ban@vidu.vn');
  }

  get registerPasswordInput(): Locator {
    return this.page.getByPlaceholder('Tạo mật khẩu mạnh');
  }

  get registerConfirmPasswordInput(): Locator {
    return this.page.getByLabel('Xác nhận mật khẩu');
  }

  get registerTermsCheckbox(): Locator {
    return this.page.getByRole('checkbox');
  }

  get registerSubmitButton(): Locator {
    return this.page.getByRole('button', { name: 'TIẾP TỤC XÁC THỰC' });
  }

  // ================= LOGIN PAGE LOCATORS =================
  get loginTabPassword(): Locator {
    return this.page.getByRole('button', { name: 'Email & mật khẩu' });
  }

  get loginTabPhone(): Locator {
    return this.page.getByRole('button', { name: 'OTP điện thoại' });
  }

  get loginEmailInput(): Locator {
    return this.page.getByPlaceholder('ban@vidu.vn');
  }

  get loginPasswordInput(): Locator {
    return this.page.getByPlaceholder('Nhập mật khẩu');
  }

  get loginSubmitButton(): Locator {
    return this.page.getByRole('button', { name: 'ĐĂNG NHẬP' });
  }

  get loginPhoneInput(): Locator {
    return this.page.getByPlaceholder('0901 234 567');
  }

  get loginSendOtpButton(): Locator {
    return this.page.getByRole('button', { name: 'GỬI MÃ OTP' });
  }

  // Toast notification
  get toastContainer(): Locator {
    return this.page.locator('.toast-stack');
  }

  get toastItem(): Locator {
    return this.page.locator('.toast-stack .toast');
  }

  // ================= HELPER METHODS =================
  /**
   * Returns the error element associated with a given field locator.
   * Traverses to parent label.field and selects small.field-message.error.
   */
  getFieldError(inputLocator: Locator): Locator {
    return inputLocator.locator('xpath=ancestor::label[contains(@class, "field")]').locator('small.field-message.error');
  }

  /**
   * Helper to inspect HTML5 native validity on an input element.
   */
  async getHtml5Validity(locator: Locator): Promise<{ valid: boolean; validationMessage: string }> {
    return await locator.evaluate((el: HTMLInputElement) => ({
      valid: el.validity.valid,
      validationMessage: el.validationMessage,
    }));
  }

  /**
   * Navigates to registration page and waits for form to be ready.
   */
  async gotoRegister() {
    await this.page.goto('/register');
    await expect(this.page.getByRole('heading', { name: 'Tạo tài khoản mới' })).toBeVisible();
  }

  /**
   * Navigates to login page and waits for form to be ready.
   */
  async gotoLogin() {
    await this.page.goto('/login');
    await expect(this.page.getByRole('heading', { name: 'Đăng nhập tài khoản' })).toBeVisible();
  }

  /**
   * Fills Register Step 1 form with partial or complete data.
   */
  async fillRegisterForm(data: RegisterFormData) {
    if (data.fullName !== undefined) {
      await this.registerFullNameInput.fill(data.fullName);
    }
    if (data.phone !== undefined) {
      await this.registerPhoneInput.fill(data.phone);
    }
    if (data.email !== undefined) {
      await this.registerEmailInput.fill(data.email);
    }
    if (data.password !== undefined) {
      await this.registerPasswordInput.fill(data.password);
    }
    if (data.confirmPassword !== undefined) {
      await this.registerConfirmPasswordInput.fill(data.confirmPassword);
    }
    if (data.acceptedTerms !== undefined) {
      const isChecked = await this.registerTermsCheckbox.isChecked();
      if (isChecked !== data.acceptedTerms) {
        await this.registerTermsCheckbox.setChecked(data.acceptedTerms);
      }
    }
  }

  /**
   * Pre-fills valid dummy data for all other fields to isolate the field under test.
   */
  async prefillValidRegisterFormExcept(field: 'email' | 'phone' | 'password' | 'confirmPassword') {
    const validData: Required<RegisterFormData> = {
      fullName: 'Nguyễn Văn Test',
      phone: '0901234567',
      email: 'testuser.valid@example.com',
      password: 'ValidPassword@123',
      confirmPassword: 'ValidPassword@123',
      acceptedTerms: true,
    };

    delete (validData as Partial<RegisterFormData>)[field];
    await this.fillRegisterForm(validData);
  }
}
