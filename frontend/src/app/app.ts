import { Component, inject, OnInit } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzLayoutModule } from 'ng-zorro-antd/layout';
import { NzSpinModule } from 'ng-zorro-antd/spin';
import { AuthStore } from './core/auth';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, NzLayoutModule, NzButtonModule, NzSpinModule],
  template: `
    <nz-layout class="shell">
      <nz-header class="header">
        <a class="brand" routerLink="/">Naxos Studio</a>
        @if (auth.user(); as user) {
          <nav class="nav">
            @if (!auth.isProfessional()) {
              <a routerLink="/" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: true }">Book</a>
            } @else {
              <a routerLink="/dashboard" routerLinkActive="active">My services &amp; availability</a>
            }
            <a routerLink="/appointments" routerLinkActive="active">Appointments</a>
          </nav>
          <span class="spacer"></span>
          <span class="who">{{ user.fullName }} · {{ user.role }}</span>
          <button nz-button nzType="default" nzSize="small" (click)="auth.logout()">Sign out</button>
        }
      </nz-header>
      <nz-content class="content">
        @if (auth.ready()) {
          <router-outlet />
        } @else {
          <div class="center"><nz-spin nzSimple nzSize="large" /></div>
        }
      </nz-content>
    </nz-layout>
  `,
  styles: `
    .shell { min-height: 100vh; }
    .header { display: flex; align-items: center; gap: 24px; padding: 0 24px; }
    .brand { color: #fff; font-weight: 600; font-size: 18px; }
    .nav { display: flex; gap: 16px; }
    .nav a { color: rgba(255,255,255,.65); }
    .nav a.active, .nav a:hover { color: #fff; }
    .spacer { flex: 1; }
    .who { color: rgba(255,255,255,.85); }
    .content { padding: 24px; max-width: 1100px; width: 100%; margin: 0 auto; }
    .center { display: flex; justify-content: center; padding: 64px; }
  `,
})
export class App implements OnInit {
  protected readonly auth = inject(AuthStore);

  ngOnInit(): void {
    void this.auth.restore();
  }
}
