(() => {
    const modal = document.querySelector('#credit-image');
    const canvas = modal.querySelector('canvas');
    const ctx = canvas.getContext('2d');
    const status = modal.querySelector('[role=status]');
    const download = modal.querySelector('[download]');
    const copy = modal.querySelector('[data-copy]');
    const date = new Intl.DateTimeFormat('es-CR', {
        day: 'numeric', month: 'long', year: 'numeric', timeZone: 'America/Costa_Rica'
    });

    // Share the same typeface and palette as the credit dashboard.
    function draw({client, balance, state}, reminder) {
        const style = getComputedStyle(document.body);
        const color = name => style.getPropertyValue('--' + name).trim();
        const ink = color('text-main');
        const muted = color('text-muted');
        const accent = color(reminder ? 'danger' : 'primary-strong');
        const title = reminder ? 'Recordatorio de pago' : 'Estado de cuenta';
        const label = reminder ? 'Monto pendiente' : state === 'credit' ? 'Saldo a favor' : 'Saldo actual';
        const message = reminder
            ? ['Le recordamos que tiene un pago pendiente.', 'Si ya lo realizó, muchas gracias.']
            : state === 'zero' ? ['Su cuenta está al día.', 'Gracias por su preferencia.']
            : ['Le compartimos el saldo de su cuenta.', 'Si tiene alguna consulta, puede escribirnos.'];
        const today = date.format(new Date());
        canvas.height = 770;

        function box(x, y, w, h, radius, fill, border) {
            ctx.beginPath();
            ctx.roundRect(x, y, w, h, radius);
            ctx.fillStyle = fill;
            ctx.fill();
            if (border) {
                ctx.lineWidth = 2;
                ctx.strokeStyle = border;
                ctx.stroke();
            }
        }
        function text(value, x, y, size, weight, fill, width = 900) {
            ctx.fillStyle = fill;
            ctx.font = weight + ' ' + size + 'px ' + style.fontFamily;
            ctx.fillText(value, x, y, width);
        }

        box(0, 0, canvas.width, canvas.height, 0, color('background'));
        box(32, 32, 1016, 706, 38, color('surface'), color('border-color'));
        const badge = reminder ? 442 : 386;
        box(85, 82, badge, 72, 36, accent + '10', accent + '40');
        ctx.save();
        ctx.translate(110, 97);
        ctx.scale(1.75, 1.75);
        ctx.fillStyle = accent;
        ctx.fill(new Path2D(reminder
            ? 'M12 22a2 2 0 0 0 2-2h-4a2 2 0 0 0 2 2M18 16V10a6 6 0 0 0-4.5-5.8V3a1.5 1.5 0 0 0-3 0v1.2A6 6 0 0 0 6 10v6l-2 2v1h16v-1z'
            : 'M2 4h20v13H2z M12 6.5a4 4 0 1 0 0 8 4 4 0 1 0 0-8 M4 19h16v2H4z'), 'evenodd');
        ctx.restore();
        text(title, 166, 130, 34, 700, accent, badge - 108);
        ctx.textAlign = 'right';
        text(today, 995, 130, 32, 500, muted, 440);
        ctx.textAlign = 'left';
        text(client.trim() ? 'Hola, ' + client.trim() : 'Hola', 85, 255, 64, 700, ink);
        text(message[0], 86, 323, 40, 400, ink);
        box(85, 369, 910, 194, 28, accent + '0d');
        text(label, 120, 429, 36, 600, accent);
        text(balance, 116, 523, 90, 800, accent, 838);
        text(message[1], 86, 631, 37, 400, muted);
        text('La Llama del Bosque', 86, 695, 35, 700, ink);

        canvas.setAttribute('aria-label', [title, client, ...message, label, balance, today].join('. '));
        modal.querySelector('h2').textContent = title;
    }

    let image;
    async function copyImage() {
        const current = image;
        try {
            await navigator.clipboard.write([new ClipboardItem({ 'image/png': current })]);
            if (image === current) status.textContent = 'Imagen copiada. Ya puede pegarla en el chat del cliente.';
        } catch {
            if (image === current) status.textContent = 'Puede descargar la imagen para adjuntarla al chat.';
        }
    }

    copy.addEventListener('click', copyImage);
    for (const button of document.querySelectorAll('[data-image]')) {
        button.addEventListener('click', () => {
            const data = button.closest('[data-client]').dataset;
            const kind = button.dataset.image;
            draw(data, kind === 'recordatorio');
            status.textContent = '';
            download.download = kind + '-' + data.client.replace(/[^\p{L}\d]+/gu, '-') + '.png';
            download.href = canvas.toDataURL('image/png');
            image = new Promise(resolve => canvas.toBlob(resolve, 'image/png'));
            copy.hidden = !navigator.clipboard?.write || !window.ClipboardItem;
            if (!copy.hidden) copyImage();
            bootstrap.Modal.getOrCreateInstance(modal).show(button);
        });
    }
})();
