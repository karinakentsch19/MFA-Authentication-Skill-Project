(() => {
  const imagePrefix = "data:image/png;base64,";

  function renderQrPreviews() {
    document.querySelectorAll(".responses-wrapper pre").forEach((response) => {
      if (response.dataset.qrPreviewRendered === "true") return;

      let body;
      try {
        body = JSON.parse(response.textContent);
      } catch {
        return;
      }

      const dataUrl = body?.qrCodeDataUrl;
      if (typeof dataUrl !== "string" || !dataUrl.startsWith(imagePrefix)) return;

      response.dataset.qrPreviewRendered = "true";
      const preview = document.createElement("figure");
      preview.style.cssText = "margin:12px 0;padding:16px;background:#fff;border:1px solid #d8d8d8;border-radius:4px;display:inline-flex;flex-direction:column;gap:8px;align-items:center";

      const image = document.createElement("img");
      image.src = dataUrl;
      image.alt = "TOTP authenticator enrollment QR code";
      image.width = 240;
      image.height = 240;
      image.style.cssText = "width:240px;height:240px;image-rendering:pixelated";

      const caption = document.createElement("figcaption");
      caption.textContent = "Scan with your authenticator app";
      caption.style.cssText = "color:#333;font:14px sans-serif";

      preview.append(image, caption);
      response.insertAdjacentElement("afterend", preview);
    });
  }

  const observer = new MutationObserver(renderQrPreviews);
  observer.observe(document.documentElement, { childList: true, subtree: true });
  renderQrPreviews();
})();
