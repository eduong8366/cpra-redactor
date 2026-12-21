import { Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth.service';

@Component({
  selector: 'app-home',
  imports: [RouterLink],
  template: `
    <h1>CPRA Redaction Assistant</h1>
    <p>
      Staff upload a document responsive to a California Public Records Act request. The assistant
      flags likely sensitive items; a staff member accepts or rejects each one, a supervisor
      approves, and the exported copy has the accepted items permanently removed.
    </p>
    <p>
      @if (auth.isAuthenticated()) {
        <a class="button" routerLink="/requests">Go to records requests</a>
      } @else {
        <a class="button" routerLink="/login">Sign in</a>
      }
    </p>
    <h2>How decisions are made</h2>
    <ul>
      <li>
        The software only <em>suggests</em>. Nothing is redacted or released without a person's
        approval.
      </li>
      <li>Every suggestion, decision and export is recorded in an audit log.</li>
      <li>
        Suggestions are not legal advice. Questions about exemptions go to the agency's counsel.
      </li>
    </ul>
  `,
})
export class Home {
  protected readonly auth = inject(AuthService);
}
