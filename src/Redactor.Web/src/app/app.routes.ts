import { Routes } from '@angular/router';

// Every route sets a unique title (WCAG 2.4.2 Page Titled).
export const routes: Routes = [
  {
    path: '',
    title: 'Home | CPRA Redaction Assistant',
    loadComponent: () => import('./pages/home/home').then((m) => m.Home),
  },
  {
    path: 'status',
    title: 'System status | CPRA Redaction Assistant',
    loadComponent: () => import('./pages/status/status').then((m) => m.Status),
  },
  {
    path: '**',
    title: 'Page not found | CPRA Redaction Assistant',
    loadComponent: () => import('./pages/not-found/not-found').then((m) => m.NotFound),
  },
];
