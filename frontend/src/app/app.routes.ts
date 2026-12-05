import { Routes } from '@angular/router';
import { authGuard, guestGuard, roleGuard } from './core/auth';

export const routes: Routes = [
  { path: 'login', canActivate: [guestGuard], loadComponent: () => import('./pages/login').then((m) => m.LoginPage) },
  { path: 'register', canActivate: [guestGuard], loadComponent: () => import('./pages/register').then((m) => m.RegisterPage) },
  { path: '', pathMatch: 'full', canActivate: [roleGuard('Client')], loadComponent: () => import('./pages/catalog').then((m) => m.CatalogPage) },
  { path: 'appointments', canActivate: [authGuard], loadComponent: () => import('./pages/appointments').then((m) => m.AppointmentsPage) },
  { path: 'dashboard', canActivate: [roleGuard('Professional')], loadComponent: () => import('./pages/dashboard').then((m) => m.DashboardPage) },
  { path: '**', redirectTo: '' },
];
