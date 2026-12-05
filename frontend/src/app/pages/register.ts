import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { NzAlertModule } from 'ng-zorro-antd/alert';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzCardModule } from 'ng-zorro-antd/card';
import { NzFormModule } from 'ng-zorro-antd/form';
import { NzInputModule } from 'ng-zorro-antd/input';
import { NzRadioModule } from 'ng-zorro-antd/radio';
import { Role, problemMessage } from '../core/api';
import { AuthStore } from '../core/auth';

/** Mirrors the backend password policy (min 8, upper, lower, digit). */
const passwordPolicy = Validators.pattern(/^(?=.*[a-z])(?=.*[A-Z])(?=.*\d).{8,128}$/);

@Component({
  selector: 'app-register',
  imports: [ReactiveFormsModule, RouterLink, NzCardModule, NzFormModule, NzInputModule, NzButtonModule, NzAlertModule, NzRadioModule],
  template: `
    <nz-card nzTitle="Create an account" class="card">
      @if (error()) { <nz-alert nzType="error" [nzMessage]="error()" class="gap" /> }
      <form nz-form [formGroup]="form" nzLayout="vertical" (ngSubmit)="submit()">
        <nz-form-item>
          <nz-form-label nzRequired>Full name</nz-form-label>
          <nz-form-control nzErrorTip="Name is required (max 120 characters)">
            <input nz-input formControlName="fullName" autocomplete="name" />
          </nz-form-control>
        </nz-form-item>
        <nz-form-item>
          <nz-form-label nzRequired>Email</nz-form-label>
          <nz-form-control nzErrorTip="A valid email is required">
            <input nz-input formControlName="email" type="email" autocomplete="username" />
          </nz-form-control>
        </nz-form-item>
        <nz-form-item>
          <nz-form-label nzRequired>Password</nz-form-label>
          <nz-form-control nzErrorTip="At least 8 characters with an uppercase letter, a lowercase letter and a digit">
            <input nz-input formControlName="password" type="password" autocomplete="new-password" />
          </nz-form-control>
        </nz-form-item>
        <nz-form-item>
          <nz-form-label nzRequired>I am a</nz-form-label>
          <nz-form-control>
            <nz-radio-group formControlName="role">
              <label nz-radio nzValue="Client">Client (book appointments)</label>
              <label nz-radio nzValue="Professional">Professional (offer services)</label>
            </nz-radio-group>
          </nz-form-control>
        </nz-form-item>
        <button nz-button nzType="primary" nzBlock [nzLoading]="loading()" [disabled]="form.invalid">Register</button>
      </form>
      <p class="gap">Already registered? <a routerLink="/login">Sign in</a></p>
    </nz-card>
  `,
  styles: `.card { max-width: 480px; margin: 32px auto; } .gap { margin: 16px 0; display: block; }`,
})
export class RegisterPage {
  private readonly fb = inject(FormBuilder);
  private readonly auth = inject(AuthStore);
  private readonly router = inject(Router);

  protected readonly loading = signal(false);
  protected readonly error = signal('');
  protected readonly form = this.fb.nonNullable.group({
    fullName: ['', [Validators.required, Validators.maxLength(120)]],
    email: ['', [Validators.required, Validators.email, Validators.maxLength(256)]],
    password: ['', [Validators.required, passwordPolicy]],
    role: ['Client' as Role, Validators.required],
  });

  protected async submit(): Promise<void> {
    if (this.form.invalid) { return; }
    this.loading.set(true);
    this.error.set('');
    try {
      const v = this.form.getRawValue();
      await this.auth.register(v.email, v.password, v.fullName, v.role);
      await this.router.navigateByUrl('/');
    } catch (e) {
      this.error.set(problemMessage(e));
    } finally {
      this.loading.set(false);
    }
  }
}
