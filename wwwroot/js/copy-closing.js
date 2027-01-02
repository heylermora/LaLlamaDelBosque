(() => {
    async function render(report) {
        const canvas = await html2canvas(report, {
            backgroundColor: '#ffffff',
            scale: 2,
            windowWidth: 800,
            logging: false,
            onclone(doc, copy) {
                copy.setAttribute('data-bs-theme', 'light');
                Object.assign(copy.style, {
                    width: '720px', maxWidth: 'none', padding: '24px',
                    background: 'white', color: '#162c32', overflowWrap: 'anywhere'
                });
                const brand = doc.createElement('strong');
                brand.textContent = 'La Llama del Bosque';
                brand.style.color = '#146c53';
                copy.prepend(brand);
                copy.querySelectorAll("[data-closing-link]").forEach(link => {
                    link.style.cssText = "color: inherit; text-decoration: none; display: block";
                });
            }
        });
        return new Promise((resolve, reject) =>
            canvas.toBlob(blob => blob ? resolve(blob) : reject(new Error('PNG')), 'image/png'));
    }

    document.addEventListener('click', async event => {
        const button = event.target.closest('[data-copy-closing]');
        if (!button || button.disabled) return;
        const target = button.getAttribute('aria-controls');
        const report = target ? document.getElementById(target) : document.querySelector('[data-closing-report]');
        if (!report) return;
        const status = button.nextElementSibling;
        button.disabled = true;
        status.textContent = 'Preparando imagen…';
        try {
            const png = render(report);
            if (navigator.clipboard?.write && window.ClipboardItem) {
                try {
                    // Safari requiere iniciar la copia durante el clic.
                    await navigator.clipboard.write([new ClipboardItem({ 'image/png': png })]);
                    status.textContent = 'Imagen copiada. Ya podés pegarla en el chat.';
                    return;
                } catch {
                    // Si se deniega el portapapeles, ofrecer el mismo archivo.
                }
            }
            const link = document.createElement('a');
            link.href = URL.createObjectURL(await png);
            link.download = button.dataset.copyClosing + '.png';
            link.click();
            setTimeout(() => URL.revokeObjectURL(link.href), 60000);
            status.textContent = 'No se pudo copiar. Se inició la descarga de la imagen.';
        } catch {
            status.textContent = 'No se pudo generar la imagen. Volvé a intentarlo.';
        } finally {
            button.disabled = false;
        }
    });
})();
