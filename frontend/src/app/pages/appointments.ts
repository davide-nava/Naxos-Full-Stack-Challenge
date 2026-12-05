import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { NzAlertModule } from 'ng-zorro-antd/alert';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzEmptyModule } from 'ng-zorro-antd/empty';
import { NzMessageService } from 'ng-zorro-antd/message';
import { NzSkeletonModule } from 'ng-zorro-antd/skeleton';
import { NzTableModule } from 'ng-zorro-antd/table';
import { NzTagModule } from 'ng-zorro-antd/tag';
import { firstValueFrom } from 'rxjs';
import { ApiService, Appointment, problemMessage } from '../core/api';
import { AuthStore } from '../core/auth';

/** "My appointments" for clients (their bookings) and professionals (bookings made with them). Times in UTC. */
@Component({
  selector: 'app-appointments',
  imports: [DatePipe, CurrencyPipe, NzTableModule, NzTagModule, NzButtonModule, NzEmptyModule, NzAlertModule, NzSkeletonModule],
  template: `
    <h2>{{ auth.isProfessional() ? 'Appointments booked with me' : 'My appointments' }}</h2>
    @if (loading()) {
      <nz-skeleton [nzActive]="true" />
    } @else if (error()) {
      <nz-alert nzType="error" [nzMessage]="error()" />
    } @else if (items().length === 0) {
      <nz-empty nzNotFoundContent="You have no appointments yet" />
    } @else {
      <nz-table #table [nzData]="items()" [nzShowPagination]="false" nzSize="middle">
        <thead>
          <tr>
            <th>When (UTC)</th>
            <th>Service</th>
            <th>{{ auth.isProfessional() ? 'Client' : 'Professional' }}</th>
            <th>Price</th>
            <th>Notes</th>
            <th>Status</th>
            <th></th>
          </tr>
        </thead>
        <tbody>
          @for (a of table.data; track a.id) {
            <tr>
              <td>{{ a.startAtUtc | date: 'EEE d MMM y, HH:mm' : 'UTC' }}–{{ a.endAtUtc | date: 'HH:mm' : 'UTC' }}</td>
              <td>{{ a.serviceName }}</td>
              <td>{{ auth.isProfessional() ? a.clientName : a.professionalName }}</td>
              <td>{{ a.price | currency: 'EUR' }}</td>
              <td>{{ a.notes }}</td>
              <td>@if (a.status === 'Confirmed') { <nz-tag nzColor="green">Confirmed</nz-tag> } @else { <nz-tag>Cancelled</nz-tag> }</td>
              <td>
                @if (canCancel(a)) {
                  @if (confirming() === a.id) {
                    <button nz-button nzDanger nzSize="small" [nzLoading]="busy() === a.id" (click)="cancel(a)">Confirm cancel</button>
                    <button nz-button nzSize="small" (click)="confirming.set(null)">Keep</button>
                  } @else {
                    <button nz-button nzSize="small" (click)="confirming.set(a.id)">Cancel</button>
                  }
                }
              </td>
            </tr>
          }
        </tbody>
      </nz-table>
    }
  `,
})
export class AppointmentsPage implements OnInit {
  protected readonly auth = inject(AuthStore);
  private readonly api = inject(ApiService);
  private readonly message = inject(NzMessageService);

  protected readonly all = signal<Appointment[]>([]);
  protected readonly loading = signal(true);
  protected readonly error = signal('');
  protected readonly confirming = signal<string | null>(null);
  protected readonly busy = signal<string | null>(null);
  protected readonly items = computed(() => this.all());

  async ngOnInit(): Promise<void> {
    try {
      this.all.set(await firstValueFrom(this.api.myAppointments()));
    } catch (e) {
      this.error.set(problemMessage(e));
    } finally {
      this.loading.set(false);
    }
  }

  protected canCancel(a: Appointment): boolean {
    return a.status === 'Confirmed' && new Date(a.startAtUtc).getTime() > Date.now();
  }

  protected async cancel(a: Appointment): Promise<void> {
    this.busy.set(a.id);
    try {
      const updated = await firstValueFrom(this.api.cancel(a.id));
      this.all.update((list) => list.map((x) => (x.id === a.id ? updated : x)));
      this.message.success('Appointment cancelled');
    } catch (e) {
      this.message.error(problemMessage(e));
    } finally {
      this.busy.set(null);
      this.confirming.set(null);
    }
  }
}
