// Image uploads and WebGL composition run on the window thread. A detached
// HTML canvas provides the same drawable surface when OffscreenCanvas is absent.
export function createCanvasSurface(width, height) {
    if (typeof OffscreenCanvas === 'function') return new OffscreenCanvas(width, height);
    const canvas = document.createElement('canvas');
    canvas.width = width;
    canvas.height = height;
    return canvas;
}
