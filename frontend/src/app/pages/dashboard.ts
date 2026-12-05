import { CurrencyPipe } from '@angular/common';
import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { NzAlertModule } from 'ng-zorro-antd/alert';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzCardModule } from 'ng-zorro-antd/card';
import { NzEmptyModule } from 'ng-zorro-antd/empty';
import { NzFormModule } from 'ng-zorro-antd/form';
import { NzInputModule } from 'ng-zorro-antd/input';
import { NzMessageService } from 'ng-zorro-antd/message';
import { NzRadioModule } from 'ng-zorro-antd/radio';
import { NzSelectModule } from 'ng-zorro-antd/select';
import { NzSkeletonModule } from 'ng-zorro-antd/skeleton';
import { NzSwitchModule } from 'ng-zorro-antd/switch';
import { NzTableModule } from 'ng-zorro-antd/table';
import { NzTagModule } from 'ng-zorro-antd/tag';
import { firstValueFrom } from 'rxjs';
import { ApiService, Availability, Service, WEEK_DAYS, WeekDay, problemMessage } from '../core/api';
import { AuthStore } from '../core/auth';

/** Professional dashboard: manage own services and availability windows (UTC). */
@Component({
  selector: 'app-dashboard',
  imports: [
    CurrencyPipe, ReactiveFormsModule, NzCardModule, NzButtonModule, NzFormModule, NzInputModule, NzTableModule, NzTagModule,
    NzSwitchModule, NzRadioModule, NzSelectModule, NzEmptyModule, NzAlertModule, NzSkeletonModule,
  ],
  template: `
    <h2>My services</h2>
    @if (loading()) {
      <nz-skeleton [nzActive]="true" />
    } @else {
      @if (services().length === 0) {
        <nz-empty nzNotFoundContent="You have not created any service yet" />
      } @else {
        <nz-table #st [nzData]="services()" [nzShowPagination]="false" nzSize="middle">
          <thead><tr><th>Name</th><th>Duration</th><th>Price</th><th>Status</th><th></th></tr></thead>
          <tbody>
            @for (s of st.data; track s.id) {
              <tr>
                <td>{{ s.name }}<br /><small class="muted">{{ s.description }}</small></td>
                <td>{{ s.durationMinutes }} min</td>
                <td>{{ s.price | currency: 'EUR' }}</td>
                <td>@if (s.isActive) { <nz-tag nzColor="green">Active</nz-tag> } @else { <nz-tag>Inactive</nz-tag> }</td>
                <td><button nz-button nzSize="small" (click)="edit(s)">Edit</button></td>
              </tr>
            }
          </tbody>
        </nz-table>
      }

      <nz-card class="gap" [nzTitle]="editingId() ? 'Edit service' : 'New service'">
        @if (serviceError()) { <nz-alert nzType="error" [nzMessage]="serviceError()" class="block" /> }
        <form nz-form [formGroup]="serviceForm" nzLayout="vertical" (ngSubmit)="saveService()">
          <div class="cols">
            <nz-form-item>
              <nz-form-label nzRequired>Name</nz-form-label>
              <nz-form-control nzErrorTip="Required (max 120 characters)"><input nz-input formControlName="name" /></nz-form-control>
            </nz-form-item>
            <nz-form-item>
              <nz-form-label nzRequired>Duration (minutes)</nz-form-label>
              <nz-form-control nzErrorTip="Between 5 and 480"><input nz-input type="number" formControlName="durationMinutes" /></nz-form-control>
            </nz-form-item>
            <nz-form-item>
              <nz-form-label nzRequired>Price (EUR)</nz-form-label>
              <nz-form-control nzErrorTip="Between 0 and 100000"><input nz-input type="number" step="0.01" formControlName="price" /></nz-form-control>
            </nz-form-item>
          </div>
          <nz-form-item>
            <nz-form-label>Description</nz-form-label>
            <nz-form-control nzErrorTip="Max 1000 characters"><textarea nz-input rows="2" formControlName="description"></textarea></nz-form-control>
          </nz-form-item>
          @if (editingId()) {
            <nz-form-item><nz-form-control><nz-switch formControlName="isActive" /> Active (bookable)</nz-form-control></nz-form-item>
          }
          <button nz-button nzType="primary" [nzLoading]="savingService()" [disabled]="serviceForm.invalid">
            {{ editingId() ? 'Save changes' : 'Create service' }}
          </button>
          @if (editingId()) { <button nz-button type="button" (click)="resetService()">Cancel</button> }
        </form>
      </nz-card>

      <h2>My availability <small class="muted">(times in UTC)</small></h2>
      @if (windows().length === 0) {
        <nz-empty nzNotFoundContent="No availability defined — clients cannot book you yet" />
      } @else {
        <nz-table #at [nzData]="sortedWindows()" [nzShowPagination]="false" nzSize="middle">
          <thead><tr><th>Day / date</th><th>From</th><th>To</th><th></th></tr></thead>
          <tbody>
            @for (w of at.data; track w.id) {
              <tr>
                <td>{{ w.specificDate ?? 'Every ' + w.dayOfWeek }}</td>
                <td>{{ w.startTime.slice(0, 5) }}</td>
                <td>{{ w.endTime.slice(0, 5) }}</td>
                <td><button nz-button nzDanger nzSize="small" [nzLoading]="deletingId() === w.id" (click)="removeWindow(w)">Remove</button></td>
              </tr>
            }
          </tbody>
        </nz-table>
      }

      <nz-card class="gap" nzTitle="Add availability window">
        @if (windowError()) { <nz-alert nzType="error" [nzMessage]="windowError()" class="block" /> }
        <form nz-form [formGroup]="windowForm" nzLayout="vertical" (ngSubmit)="addWindow()">
          <nz-radio-group formControlName="kind" class="block">
            <label nz-radio nzValue="weekly">Weekly (recurring)</label>
            <label nz-radio nzValue="date">Specific date</label>
          </nz-radio-group>
          <div class="cols">
            @if (windowForm.controls.kind.value === 'weekly') {
              <nz-form-item>
                <nz-form-label nzRequired>Day</nz-form-label>
                <nz-form-control>
                  <nz-select formControlName="day">
                    @for (d of days; track d) { <nz-option [nzValue]="d" [nzLabel]="d" /> }
                  </nz-select>
                </nz-form-control>
              </nz-form-item>
            } @else {
              <nz-form-item>
                <nz-form-label nzRequired>Date</nz-form-label>
                <nz-form-control nzErrorTip="Required"><input nz-input type="date" formControlName="date" /></nz-form-control>
              </nz-form-item>
            }
            <nz-form-item>
              <nz-form-label nzRequired>From</nz-form-label>
              <nz-form-control><input nz-input type="time" formControlName="start" /></nz-form-control>
            </nz-form-item>
            <nz-form-item>
              <nz-form-label nzRequired>To</nz-form-label>
              <nz-form-control [nzErrorTip]="'End must be after start'" [nzValidateStatus]="windowForm.hasError('range') ? 'error' : ''">
                <input nz-input type="time" formControlName="end" />
              </nz-form-control>
            </nz-form-item>
          </div>
          <button nz-button nzType="primary" [nzLoading]="savingWindow()" [disabled]="windowForm.invalid">Add window</button>
        </form>
      </nz-card>
    }
  `,
  styles: `
    .gap { margin: 16px 0 32px; display: block; }
    .block { display: block; margin-bottom: 16px; }
    .cols { display: grid; grid-template-columns: repeat(auto-fit, minmax(180px, 1fr)); gap: 16px; }
    .muted { color: rgba(0,0,0,.45); font-weight: normal; }
    button + button { margin-left: 8px; }
  `,
})
export class DashboardPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthStore);
  private readonly fb = inject(FormBuilder);
  private readonly message = inject(NzMessageService);

  protected readonly days = WEEK_DAYS;
  protected readonly loading = signal(true);
  protected readonly services = signal<Service[]>([]);
  protected readonly windows = signal<Availability[]>([]);
  protected readonly sortedWindows = computed(() =>
    [...this.windows()].sort((a, b) => this.sortKey(a).localeCompare(this.sortKey(b))));

  protected readonly editingId = signal<string | null>(null);
  protected readonly savingService = signal(false);
  protected readonly serviceError = signal('');
  protected readonly savingWindow = signal(false);
  protected readonly windowError = signal('');
  protected readonly deletingId = signal<string | null>(null);

  protected readonly serviceForm = this.fb.nonNullable.group({
    name: ['', [Validators.required, Validators.maxLength(120)]],
    description: ['', Validators.maxLength(1000)],
    durationMinutes: [30, [Validators.required, Validators.min(5), Validators.max(480)]],
    price: [0, [Validators.required, Validators.min(0), Validators.max(100000)]],
    isActive: [true],
  });

  protected readonly windowForm = this.fb.nonNullable.group(
    {
      kind: ['weekly' as 'weekly' | 'date'],
      day: ['Monday' as WeekDay],
      date: [''],
      start: ['09:00', Validators.required],
      end: ['17:00', Validators.required],
    },
    {
      validators: (g) => {
        const { kind, date, start, end } = g.getRawValue() as { kind: string; date: string; start: string; end: string };
        if (kind === 'date' && !date) { return { date: true }; }
        return start && end && end <= start ? { range: true } : null;
      },
    },
  );

  async ngOnInit(): Promise<void> {
    try {
      await Promise.all([this.loadServices(), this.loadWindows()]);
    } catch (e) {
      this.message.error(problemMessage(e));
    } finally {
      this.loading.set(false);
    }
  }

  protected edit(s: Service): void {
    this.editingId.set(s.id);
    this.serviceForm.setValue({
      name: s.name, description: s.description, durationMinutes: s.durationMinutes, price: s.price, isActive: s.isActive,
    });
  }

  protected resetService(): void {
    this.editingId.set(null);
    this.serviceForm.reset({ name: '', description: '', durationMinutes: 30, price: 0, isActive: true });
  }

  protected async saveService(): Promise<void> {
    if (this.serviceForm.invalid) { return; }
    this.savingService.set(true);
    this.serviceError.set('');
    try {
      const v = this.serviceForm.getRawValue();
      const id = this.editingId();
      if (id) {
        await firstValueFrom(this.api.updateService(id, v));
      } else {
        await firstValueFrom(this.api.createService({ name: v.name, description: v.description, durationMinutes: v.durationMinutes, price: v.price }));
      }
      this.message.success(id ? 'Service updated' : 'Service created');
      this.resetService();
      await this.loadServices();
    } catch (e) {
      this.serviceError.set(problemMessage(e));
    } finally {
      this.savingService.set(false);
    }
  }

  protected async addWindow(): Promise<void> {
    if (this.windowForm.invalid) { return; }
    this.savingWindow.set(true);
    this.windowError.set('');
    try {
      const v = this.windowForm.getRawValue();
      await firstValueFrom(this.api.createAvailability({
        dayOfWeek: v.kind === 'weekly' ? v.day : null,
        specificDate: v.kind === 'date' ? v.date : null,
        startTime: `${v.start}:00`,
        endTime: `${v.end}:00`,
      }));
      this.message.success('Availability added');
      await this.loadWindows();
    } catch (e) {
      this.windowError.set(problemMessage(e));
    } finally {
      this.savingWindow.set(false);
    }
  }

  protected async removeWindow(w: Availability): Promise<void> {
    this.deletingId.set(w.id);
    try {
      await firstValueFrom(this.api.deleteAvailability(w.id));
      this.windows.update((list) => list.filter((x) => x.id !== w.id));
      this.message.success('Availability removed');
    } catch (e) {
      this.message.error(problemMessage(e));
    } finally {
      this.deletingId.set(null);
    }
  }

  private async loadServices(): Promise<void> {
    this.services.set(await firstValueFrom(this.api.myServices()));
  }

  private async loadWindows(): Promise<void> {
    const me = this.auth.user();
    if (me) {
      this.windows.set(await firstValueFrom(this.api.availability(me.id)));
    }
  }

  private sortKey(a: Availability): string {
    const day = a.specificDate ? `1-${a.specificDate}` : `0-${WEEK_DAYS.indexOf(a.dayOfWeek as WeekDay)}`;
    return `${day}-${a.startTime}`;
  }
}
