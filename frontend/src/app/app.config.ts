import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideHttpClient, withFetch } from '@angular/common/http';
import { provideRouter, withComponentInputBinding } from '@angular/router';
import { provideNzIcons } from 'ng-zorro-antd/icon';
import { provideNzI18n, en_US } from 'ng-zorro-antd/i18n';
import {
  CheckCircleFill, CloseCircleFill, CloseOutline, DownOutline, ExclamationCircleFill,
  InfoCircleFill, LoadingOutline, SearchOutline,
} from '@ant-design/icons-angular/icons';
import { routes } from './app.routes';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes, withComponentInputBinding()),
    provideHttpClient(withFetch()),
    provideNzI18n(en_US),
    provideNzIcons([
      CheckCircleFill, CloseCircleFill, CloseOutline, DownOutline, ExclamationCircleFill,
      InfoCircleFill, LoadingOutline, SearchOutline,
    ]),
  ],
};
