import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { App } from './app';

describe('App shell', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [provideRouter([])],
    }).compileComponents();
  });

  function render(): HTMLElement {
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('provides a skip link as the first focusable element', () => {
    const el = render();
    const first = el.querySelector('a, button');
    expect(first?.textContent).toContain('Skip to main content');
    expect(first?.getAttribute('href')).toBe('#main-content');
  });

  it('has banner, navigation, main and contentinfo landmarks', () => {
    const el = render();
    expect(el.querySelector('header')).toBeTruthy();
    expect(el.querySelector('nav[aria-label="Primary"]')).toBeTruthy();
    expect(el.querySelector('main#main-content')).toBeTruthy();
    expect(el.querySelector('footer')).toBeTruthy();
  });

  it('moves focus to main when the skip link is activated', () => {
    const el = render();
    document.body.appendChild(el);
    (el.querySelector('.skip-link') as HTMLAnchorElement).click();
    expect(document.activeElement?.id).toBe('main-content');
    el.remove();
  });

  it('always shows the not-legal-advice notice', () => {
    expect(render().textContent).toContain('not legal advice');
  });
});
