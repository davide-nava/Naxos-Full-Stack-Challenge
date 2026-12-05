import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

export type Role = 'Client' | 'Professional';
export type AppointmentStatus = 'Confirmed' | 'Cancelled';
export type WeekDay = 'Sunday' | 'Monday' | 'Tuesday' | 'Wednesday' | 'Thursday' | 'Friday' | 'Saturday';

export const WEEK_DAYS: WeekDay[] = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'];

export interface User { id: string; email: string; fullName: string; role: Role; }
export interface Professional { id: string; fullName: string; }
export interface Service {
  id: string; professionalId: string; professionalName: string; name: string; description: string;
  durationMinutes: number; price: number; isActive: boolean;
}
export interface ServiceInput { name: string; description: string; durationMinutes: number; price: number; }
export interface Availability {
  id: string; professionalId: string; dayOfWeek: WeekDay | null; specificDate: string | null;
  startTime: string; endTime: string;
}
export interface AvailabilityInput {
  dayOfWeek: WeekDay | null; specificDate: string | null; startTime: string; endTime: string;
}
export interface Slot { startAtUtc: string; endAtUtc: string; }
export interface Appointment {
  id: string; clientId: string; clientName: string; professionalId: string; professionalName: string;
  serviceId: string; serviceName: string; price: number; startAtUtc: string; endAtUtc: string;
  status: AppointmentStatus; notes: string | null; createdAt: string;
}

/** Extracts a human readable message from an RFC 9457 ProblemDetails response. */
export function problemMessage(error: unknown): string {
  if (error instanceof HttpErrorResponse) {
    const body = error.error as { detail?: string; title?: string; errors?: Record<string, string[]> } | null;
    if (body?.errors) {
      return Object.values(body.errors).flat().join(' ');
    }
    if (body?.detail) {
      return body.detail;
    }
    if (error.status === 0) {
      return 'The server is unreachable. Is the API running?';
    }
    if (error.status === 429) {
      return 'Too many attempts. Please wait a moment.';
    }
    return body?.title ?? `Unexpected error (${error.status}).`;
  }
  return 'Unexpected error.';
}

/** Thin typed wrapper over the REST API (cookie auth is sent automatically, same origin via proxy). */
@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/v1';

  me(): Observable<User> { return this.http.get<User>(`${this.base}/auth/me`); }
  login(email: string, password: string): Observable<User> {
    return this.http.post<User>(`${this.base}/auth/login`, { email, password });
  }
  register(email: string, password: string, fullName: string, role: Role): Observable<User> {
    return this.http.post<User>(`${this.base}/auth/register`, { email, password, fullName, role });
  }
  logout(): Observable<void> { return this.http.post<void>(`${this.base}/auth/logout`, {}); }

  professionals(): Observable<Professional[]> { return this.http.get<Professional[]>(`${this.base}/professionals`); }
  services(professionalId?: string | null): Observable<Service[]> {
    return this.http.get<Service[]>(`${this.base}/services`, { params: professionalId ? { professionalId } : {} });
  }
  myServices(): Observable<Service[]> {
    return this.http.get<Service[]>(`${this.base}/services`, { params: { mine: true } });
  }
  createService(input: ServiceInput): Observable<Service> { return this.http.post<Service>(`${this.base}/services`, input); }
  updateService(id: string, input: ServiceInput & { isActive: boolean }): Observable<Service> {
    return this.http.put<Service>(`${this.base}/services/${id}`, input);
  }
  slots(serviceId: string, date: string): Observable<Slot[]> {
    return this.http.get<Slot[]>(`${this.base}/services/${serviceId}/slots`, { params: { date } });
  }

  availability(professionalId: string): Observable<Availability[]> {
    return this.http.get<Availability[]>(`${this.base}/professionals/${professionalId}/availability`);
  }
  createAvailability(input: AvailabilityInput): Observable<Availability> {
    return this.http.post<Availability>(`${this.base}/availability`, input);
  }
  deleteAvailability(id: string): Observable<void> { return this.http.delete<void>(`${this.base}/availability/${id}`); }

  myAppointments(): Observable<Appointment[]> { return this.http.get<Appointment[]>(`${this.base}/appointments/mine`); }
  book(serviceId: string, startAt: string, notes: string | null): Observable<Appointment> {
    return this.http.post<Appointment>(`${this.base}/appointments`, { serviceId, startAt, notes });
  }
  cancel(id: string): Observable<Appointment> { return this.http.post<Appointment>(`${this.base}/appointments/${id}/cancel`, {}); }
}
