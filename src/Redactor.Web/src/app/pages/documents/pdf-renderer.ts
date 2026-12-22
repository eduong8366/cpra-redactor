import { Injectable } from '@angular/core';

/** A rectangle as fractions (0–1) of the rendered page, from the top left. */
export interface PageFraction {
  left: number;
  top: number;
  width: number;
  height: number;
}

/** Maps PDF user-space rectangles onto a rendered page. */
export interface PageGeometry {
  pageNumber: number;
  /**
   * Converts a rectangle in PDF points (origin bottom left, before rotation) to fractions of the page as
   * displayed. Fractions keep the overlay aligned when the canvas is scaled by CSS.
   */
  toFraction(x0: number, y0: number, x1: number, y1: number): PageFraction;
  /** The reverse: a rectangle drawn on the displayed page, in PDF points (origin bottom left). */
  toPoints(fraction: PageFraction): PdfRect;
}

/** PDF points, origin at the bottom left of the page, before rotation. */
export interface PdfRect {
  x0: number;
  y0: number;
  x1: number;
  y1: number;
}

/** An open PDF. Call destroy() when done to free the worker's memory. */
export interface PdfHandle {
  readonly pageCount: number;
  /** Draws a page into the canvas, scaled to the given CSS width. */
  render(pageNumber: number, canvas: HTMLCanvasElement, cssWidth: number): Promise<PageGeometry>;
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

        // The unscaled viewport applies the page's rotation and crop box offset.
        return {
          pageNumber,
          toFraction(x0, y0, x1, y1) {
            const [ax, ay] = base.convertToViewportPoint(x0, y0) as [number, number];
            const [bx, by] = base.convertToViewportPoint(x1, y1) as [number, number];
            return {
              left: Math.min(ax, bx) / base.width,
              top: Math.min(ay, by) / base.height,
              width: Math.abs(bx - ax) / base.width,
              height: Math.abs(by - ay) / base.height,
            };
          },
          toPoints(f) {
            const [ax, ay] = base.convertToPdfPoint(f.left * base.width, f.top * base.height) as [
              number,
              number,
            ];
            const [bx, by] = base.convertToPdfPoint(
              (f.left + f.width) * base.width,
              (f.top + f.height) * base.height,
            ) as [number, number];
            return {
              x0: Math.min(ax, bx),
              y0: Math.min(ay, by),
              x1: Math.max(ax, bx),
              y1: Math.max(ay, by),
            };
          },
        };
      },
      destroy: () => task.destroy(),
    };
  }
}
