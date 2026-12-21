import { Injectable } from '@angular/core';

/** An open PDF. Call destroy() when done to free the worker's memory. */
export interface PdfHandle {
  readonly pageCount: number;
  /** Draws a page into the canvas, scaled to the given CSS width. */
  render(pageNumber: number, canvas: HTMLCanvasElement, cssWidth: number): Promise<void>;
  destroy(): Promise<void>;
}

/**
 * Renders pages with pdf.js. The library is loaded on first use, so pages that never show a PDF do not
 * download it. The worker script is copied to /pdfjs/ by the build (angular.json assets).
 */
@Injectable({ providedIn: 'root' })
export class PdfRenderer {
  async open(data: ArrayBuffer): Promise<PdfHandle> {
    const pdfjs = await import('pdfjs-dist');
    pdfjs.GlobalWorkerOptions.workerSrc = '/pdfjs/pdf.worker.min.mjs';

    const task = pdfjs.getDocument({
      data: new Uint8Array(data),
      // The document is displayed, not interacted with: no scripting, forms or XFA.
      enableXfa: false,
      stopAtErrors: false,
    });
    const pdf = await task.promise;

    return {
      pageCount: pdf.numPages,
      async render(pageNumber, canvas, cssWidth) {
        const page = await pdf.getPage(pageNumber);
        const base = page.getViewport({ scale: 1 });
        const scale = cssWidth / base.width;
        const pixelRatio = window.devicePixelRatio || 1;
        const viewport = page.getViewport({ scale: scale * pixelRatio });

        canvas.width = Math.floor(viewport.width);
        canvas.height = Math.floor(viewport.height);
        canvas.style.width = `${Math.floor(viewport.width / pixelRatio)}px`;
        canvas.style.height = `${Math.floor(viewport.height / pixelRatio)}px`;

        await page.render({ canvas, viewport }).promise;
      },
      destroy: () => task.destroy(),
    };
  }
}
