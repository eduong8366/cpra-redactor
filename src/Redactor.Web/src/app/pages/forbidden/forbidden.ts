import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';

@Component({
  selector: 'app-forbidden',
  imports: [RouterLink],
  template: `
    <h1>You do not have access to this page</h1>
    <p>
      This page is for supervisors. If you need access, ask your supervisor.
      <a routerLink="/requests">Go to records requests</a>.
    </p>
  `,
})
export class Forbidden {}
