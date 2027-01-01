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

    function shape(path, color) {
        ctx.fillStyle = color;
        ctx.fill(new Path2D(path));
    }

    function text(value, x, y, size, color, weight = 400, width = 924) {
        ctx.fillStyle = color;
        ctx.font = weight + ' ' + size + 'px Arial, sans-serif';
        ctx.fillText(value, x, y, width);
    }

    function landscape(colors) {
        const [sun, far, middle, near, dark] = colors;
        ctx.fillStyle = sun;
        ctx.beginPath();
        ctx.arc(806, 844, 124, 0, Math.PI * 2);
        ctx.fill();
        shape('M0 769 Q165 724 355 831 T708 840 T1080 789 V1080 H0Z', far);
        shape('M0 867 Q174 775 402 876 T813 899 Q974 834 1080 844 V1080 H0Z', middle);
        shape('M0 904 Q245 1007 518 927 T1080 936 V1080 H0Z', near);
        shape('M0 949 Q234 890 540 990 T1080 941 V1080 H0Z', dark);
        const pine = new Path2D('M0 -100 L-15 -65 L-8 -67 L-22 -39 L-12 -42 L-27 -12 L-3 -14 L-3 0 H3 V-14 L27 -12 L12 -42 L22 -39 L8 -67 L15 -65Z');
        for (const [x, y, scale] of [[0,990,2.2],[63,989,1.7],[127,972,2.0],[197,980,1.4],
            [248,975,1],[300,986,1.3],[361,985,.74],[884,1020,1.1],[944,1010,1.65],[1006,1000,1.34],[1070,980,2.2]]) {
            ctx.save();
            ctx.translate(x, y);
            ctx.scale(scale, scale);
            ctx.fillStyle = dark;
            ctx.fill(pine);
            ctx.restore();
        }
    }

    function draw({client, balance, state}, reminder) {
        const ink = reminder ? '#502336' : '#103c3c';
        const accent = reminder ? '#a23831' : '#086c62';
        const sky = ctx.createLinearGradient(0, 0, 0, 900);
        sky.addColorStop(0, '#fffdf7');
        sky.addColorStop(1, reminder ? '#ffdfc3' : '#d3f3e9');
        ctx.fillStyle = sky;
        ctx.fillRect(0, 0, 1080, 1080);

        // Marca y fecha
        shape('M105 48 C119 75 82 81 82 107 A34 34 0 0 0 150 107 Q150 89 133 73 Q135 91 124 94 Q134 64 105 48Z', accent);
        shape('M115 96 Q117 109 106 118 Q98 131 116 141 Q142 128 115 96Z', '#ffcf72');
        text('La Llama del Bosque', 169, 112, 39, ink, 700, 448);
        ctx.textAlign = 'right';
        const today = date.format(new Date());
        text(today, 1002, 111, 31, ink, 400, 372);
        ctx.textAlign = 'left';
        ctx.fillStyle = ink + '30';
        ctx.fillRect(78, 179, 924, 2);

        const title = reminder ? 'Recordatorio de pago' : 'Estado de cuenta';
        const label = reminder ? 'Monto pendiente' : state === 'credit' ? 'Saldo a favor' : 'Saldo actual';
        const message = reminder
            ? ['Le recordamos que tiene un saldo pendiente.', 'Si ya realizó el pago, muchas gracias.']
            : state === 'zero' ? ['Su cuenta está al día.', 'Gracias por su preferencia.']
            : ['Le compartimos el saldo de su cuenta.', 'Si tiene alguna consulta, puede escribirnos.'];

        text(title.toUpperCase(), 78, 257, 32, accent, 700);
        const greeting = client.trim() ? 'Hola, ' + client.trim() : 'Hola';
        text(greeting, 76, 338, 72, ink, 700);
        text(message[0], 78, 414, 42, ink);
        text(message[1], 78, 471, 42, ink);
        text(label, 78, 576, 37, accent, 700);
        text(balance, 72, 695, 126, ink, 700, 912);
        landscape(reminder
            ? ['#ffaf55','#efa07a','#d96c56','#a33c45','#59243a']
            : ['#ffcf68','#99d6ba','#50b29c','#18776e','#103c3c']);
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
