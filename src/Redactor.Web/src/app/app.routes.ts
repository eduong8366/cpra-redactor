import { Routes } from '@angular/router';
import { anonymousGuard, authGuard, supervisorGuard } from './core/auth.guards';

const suffix = ' | CPRA Redaction Assistant';

// Every route sets a unique title (WCAG 2.4.2 Page Titled).
export const routes: Routes = [
  {
    path: '',
    title: 'Home' + suffix,
    loadComponent: () => import('./pages/home/home').then((m) => m.Home),
  },
  {
    path: 'login',
    title: 'Sign in' + suffix,
    canActivate: [anonymousGuard],
    loadComponent: () => import('./pages/login/login').then((m) => m.Login),
  },
  {
    path: 'requests',
    title: 'Records requests' + suffix,
    canActivate: [authGuard],
    loadComponent: () => import('./pages/requests/request-list').then((m) => m.RequestList),
  },
  {
    path: 'requests/new',
    title: 'New records request' + suffix,
    canActivate: [authGuard],
    loadComponent: () => import('./pages/requests/request-form').then((m) => m.RequestForm),
  },
  {
    path: 'requests/:id',
    title: 'Records request' + suffix,
    canActivate: [authGuard],
    loadComponent: () => import('./pages/requests/request-form').then((m) => m.RequestForm),
  },
  {
    path: 'documents/:id',
    title: 'Document' + suffix,
    canActivate: [authGuard],
    loadComponent: () => import('./pages/documents/document-view').then((m) => m.DocumentView),
  },
  {
    path: 'audit',
    title: 'Audit log' + suffix,
    canActivate: [supervisorGuard],
    loadComponent: () => import('./pages/audit/audit-log').then((m) => m.AuditLog),
  },
  {
    path: 'holidays',
    title: 'Holiday calendar' + suffix,
    canActivate: [supervisorGuard],
    loadComponent: () => import('./pages/holidays/holidays').then((m) => m.Holidays),
  },
  {
    path: 'status',
    title: 'System status' + suffix,
    loadComponent: () => import('./pages/status/status').then((m) => m.Status),
  },
  {
    path: 'forbidden',
    title: 'Access denied' + suffix,
    loadComponent: () => import('./pages/forbidden/forbidden').then((m) => m.Forbidden),
  },
  {
    path: '**',
    title: 'Page not found' + suffix,
    loadComponent: () => import('./pages/not-found/not-found').then((m) => m.NotFound),
  },
];
