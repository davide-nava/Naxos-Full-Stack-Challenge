import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { NzAlertModule } from 'ng-zorro-antd/alert';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzCardModule } from 'ng-zorro-antd/card';
import { NzFormModule } from 'ng-zorro-antd/form';
import { NzInputModule } from 'ng-zorro-antd/input';
import { problemMessage } from '../core/api';
import { AuthStore } from '../core/auth';

@Component({
  selector: 'app-login',
  imports: [ReactiveFormsModule, RouterLink, NzCardModule, NzFormModule, NzInputModule, NzButtonModule, NzAlertModule],
  template: `
    <nz-card nzTitle="Sign in" class="card">
      @if (error()) { <nz-alert nzType="error" [nzMessage]="error()" class="gap" /> }
      <form nz-form [formGroup]="form" nzLayout="vertical" (ngSubmit)="submit()">
        <nz-form-item>
          <nz-form-label nzRequired>Email</nz-form-label>
          <nz-form-control nzErrorTip="A valid email is required">
            <input nz-input formControlName="email" type="email" autocomplete="username" />
          </nz-form-control>
        </nz-form-item>
        <nz-form-item>
          <nz-form-label nzRequired>Password</nz-form-label>
          <nz-form-control nzErrorTip="Password is required">
            <input nz-input formControlName="password" type="password" autocomplete="current-password" />
          </nz-form-control>
        </nz-form-item>
        <button nz-button nzType="primary" nzBlock [nzLoading]="loading()" [disabled]="form.invalid">Sign in</button>
      </form>
      <p class="gap">No account? <a routerLink="/register">Register</a></p>
      <details>
        <summary>Demo accounts (password <code>Demo#1234</code>)</summary>
        <ul>
          @for (acc of demo; track acc) {
            <li><a (click)="fill(acc)">{{ acc }}</a></li>
          }
        </ul>
      </details>
    </nz-card>
  `,
  styles: `.card { max-width: 420px; margin: 32px auto; } .gap { margin: 16px 0; display: block; } a { cursor: pointer; }`,
})
export class LoginPage {
  private readonly fb = inject(FormBuilder);
  private readonly auth = inject(AuthStore);
  private readonly router = inject(Router);

  protected readonly loading = signal(false);
  protected readonly error = signal('');
  protected readonly demo = ['chiara.client@naxos.test', 'john.client@naxos.test', 'alice.pro@naxos.test', 'marco.pro@naxos.test'];
  protected readonly form = this.fb.nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', Validators.required],
  });

  protected fill(email: string): void {
    this.form.setValue({ email, password: 'Demo#1234' });
  }

  protected async submit(): Promise<void> {
    if (this.form.invalid) { return; }
    this.loading.set(true);
    this.error.set('');
    try {
      const { email, password } = this.form.getRawValue();
      await this.auth.login(email, password);
      await this.router.navigateByUrl('/');
    } catch (e) {
      this.error.set(problemMessage(e));
    } finally {
      this.loading.set(false);
    }
  }
}
