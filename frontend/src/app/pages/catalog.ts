import { CurrencyPipe, DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { NzAlertModule } from 'ng-zorro-antd/alert';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzCardModule } from 'ng-zorro-antd/card';
import { NzEmptyModule } from 'ng-zorro-antd/empty';
import { NzInputModule } from 'ng-zorro-antd/input';
import { NzMessageService } from 'ng-zorro-antd/message';
import { NzSelectModule } from 'ng-zorro-antd/select';
import { NzSkeletonModule } from 'ng-zorro-antd/skeleton';
import { NzSpinModule } from 'ng-zorro-antd/spin';
import { firstValueFrom } from 'rxjs';
import { ApiService, Professional, Service, Slot, problemMessage } from '../core/api';

/** Service catalog + availability explorer + booking flow (clients). All times are UTC. */
@Component({
  selector: 'app-catalog',
  imports: [
    DatePipe, CurrencyPipe, FormsModule, NzCardModule, NzButtonModule, NzSelectModule, NzEmptyModule, NzSpinModule,
    NzAlertModule, NzInputModule, NzSkeletonModule,
  ],
  template: `
    <h2>Book an appointment</h2>
    <div class="filter">
      <span>Professional</span>
      <nz-select [ngModel]="professionalId()" (ngModelChange)="onProfessional($event)" nzPlaceHolder="All professionals" nzAllowClear style="min-width: 240px">
        @for (p of professionals(); track p.id) {
          <nz-option [nzValue]="p.id" [nzLabel]="p.fullName" />
        }
      </nz-select>
    </div>

    @if (loading()) {
      <div class="grid">
        @for (i of [1, 2, 3]; track i) { <nz-card><nz-skeleton [nzActive]="true" /></nz-card> }
      </div>
    } @else if (loadError()) {
      <nz-alert nzType="error" [nzMessage]="loadError()" />
    } @else if (services().length === 0) {
      <nz-empty nzNotFoundContent="No services available" />
    } @else {
      <div class="grid">
        @for (s of services(); track s.id) {
          <nz-card [nzTitle]="s.name" [class.selected]="selected()?.id === s.id">
            <p class="muted">{{ s.professionalName }}</p>
            <p>{{ s.description }}</p>
            <p><strong>{{ s.durationMinutes }} min</strong> · {{ s.price | currency: 'EUR' }}</p>
            <button nz-button nzType="primary" (click)="select(s)">Choose a time</button>
          </nz-card>
        }
      </div>
    }

    @if (selected(); as svc) {
      <nz-card class="panel" [nzTitle]="'Book: ' + svc.name + ' with ' + svc.professionalName">
        @if (bookError()) { <nz-alert nzType="error" nzShowIcon [nzMessage]="bookError()" class="gap" /> }
        <div class="row">
          <label for="date">Date (UTC)</label>
          <input id="date" nz-input type="date" [min]="today" [ngModel]="date()" (ngModelChange)="onDate($event)" style="width: 180px" />
        </div>

        <h4>Available times (UTC)</h4>
        @if (slotsLoading()) {
          <nz-spin />
        } @else if (slots().length === 0) {
          <nz-empty nzNotFoundContent="No free slots on this date" />
        } @else {
          <div class="slots">
            @for (slot of slots(); track slot.startAtUtc) {
              <button nz-button [nzType]="slot.startAtUtc === slotStart() ? 'primary' : 'default'" (click)="slotStart.set(slot.startAtUtc)">
                {{ slot.startAtUtc | date: 'HH:mm' : 'UTC' }}
              </button>
            }
          </div>
        }

        <div class="row">
          <textarea nz-input rows="2" maxlength="500" placeholder="Notes for the professional (optional)" [(ngModel)]="notes"></textarea>
        </div>
        <button nz-button nzType="primary" [nzLoading]="booking()" [disabled]="!slotStart()" (click)="book(svc)">
          Confirm booking
        </button>
        <button nz-button nzType="default" (click)="selected.set(null)">Close</button>
      </nz-card>
    }
  `,
  styles: `
    .filter { display: flex; gap: 12px; align-items: center; margin-bottom: 16px; }
    .grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(260px, 1fr)); gap: 16px; }
    .selected { outline: 2px solid #1677ff; }
    .muted { color: rgba(0,0,0,.45); }
    .panel { margin-top: 24px; }
    .row { margin: 16px 0; display: flex; gap: 12px; align-items: center; }
    .slots { display: flex; flex-wrap: wrap; gap: 8px; margin-bottom: 8px; }
    .gap { margin-bottom: 16px; display: block; }
    button + button { margin-left: 8px; }
  `,
})
export class CatalogPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);
  private readonly message = inject(NzMessageService);

  protected readonly today = new Date().toISOString().slice(0, 10);
  protected readonly professionals = signal<Professional[]>([]);
  protected readonly professionalId = signal<string | null>(null);
  protected readonly services = signal<Service[]>([]);
  protected readonly loading = signal(true);
  protected readonly loadError = signal('');

  protected readonly selected = signal<Service | null>(null);
  protected readonly date = signal(this.today);
  protected readonly slots = signal<Slot[]>([]);
  protected readonly slotsLoading = signal(false);
  protected readonly slotStart = signal<string | null>(null);
  protected readonly booking = signal(false);
  protected readonly bookError = signal('');
  protected notes = '';

  async ngOnInit(): Promise<void> {
    try {
      this.professionals.set(await firstValueFrom(this.api.professionals()));
    } catch (e) {
      this.loadError.set(problemMessage(e));
    }
    await this.loadServices();
  }

  protected async onProfessional(id: string | null): Promise<void> {
    this.professionalId.set(id);
    this.selected.set(null);
    await this.loadServices();
  }

  protected async select(service: Service): Promise<void> {
    this.selected.set(service);
    this.bookError.set('');
    await this.loadSlots();
  }

  protected async onDate(value: string): Promise<void> {
    if (!value) { return; }
    this.date.set(value);
    await this.loadSlots();
  }

  protected async book(service: Service): Promise<void> {
    const start = this.slotStart();
    if (!start) { return; }
    this.booking.set(true);
    this.bookError.set('');
    try {
      await firstValueFrom(this.api.book(service.id, start, this.notes.trim() || null));
      this.message.success('Appointment confirmed');
      await this.router.navigateByUrl('/appointments');
    } catch (e) {
      this.bookError.set(problemMessage(e));
      if (e instanceof HttpErrorResponse && e.status === 409) {
        this.message.warning('That time was just taken — please pick another slot.');
        await this.loadSlots(); // refresh so the taken slot disappears
      }
    } finally {
      this.booking.set(false);
    }
  }

  private async loadServices(): Promise<void> {
    this.loading.set(true);
    this.loadError.set('');
    try {
      this.services.set(await firstValueFrom(this.api.services(this.professionalId())));
    } catch (e) {
      this.loadError.set(problemMessage(e));
    } finally {
      this.loading.set(false);
    }
  }

  private async loadSlots(): Promise<void> {
    const service = this.selected();
    if (!service) { return; }
    this.slotsLoading.set(true);
    this.slotStart.set(null);
    try {
      this.slots.set(await firstValueFrom(this.api.slots(service.id, this.date())));
    } catch (e) {
      this.slots.set([]);
      this.bookError.set(problemMessage(e));
    } finally {
      this.slotsLoading.set(false);
    }
  }
}
