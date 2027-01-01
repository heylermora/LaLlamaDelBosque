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

    function drawValley(reminder) {
        const [light, ridge, hill, forest, shade] = reminder
            ? ['#ffecd8', '#ffcbb7', '#f99f91', '#cd6370', '#853c5a']
            : ['#e4f4ff', '#b7dafb', '#84baee', '#427ccc', '#204b91'];
        ctx.save();
        ctx.beginPath();
        ctx.roundRect(33, 33, 1014, 842, 37);
        ctx.clip();
        const path = (d, fill) => {
            ctx.fillStyle = fill;
            ctx.fill(new Path2D(d));
        };
        const sky = ctx.createLinearGradient(0, 562, 0, 835);
        sky.addColorStop(0, '#ffffff00');
        sky.addColorStop(1, light);
        ctx.fillStyle = sky;
        ctx.fillRect(32, 562, 1016, 314);
        ctx.fillStyle = reminder ? '#ffbc6b' : '#ffdc88';
        ctx.beginPath();
        ctx.arc(917, 664, 61, 0, Math.PI * 2);
        ctx.fill();
        path('M30 768 Q98 719 215 747 T471 755 L597 711 L661 720 L767 652 L805 649 L889 702 L975 659 L1050 694 V880 H30Z', ridge);
        path('M415 798 L634 731 L713 703 L769 652 L805 649 L778 679 L789 676 L738 722 L859 704 L941 675 L1050 705 V880 H415Z', hill);
        path('M30 735 C253 702 350 806 536 790 S819 725 1050 717 L1050 880 H30Z', light);
        path('M30 753 Q119 719 278 766 T594 819 Q731 768 817 762 T1050 694 V880 H30Z', hill);
        path('M30 786 C193 739 349 855 560 819 Q792 770 1050 738 V880 H30Z', forest);
        path('M30 812 Q164 775 362 841 T763 834 Q963 791 1050 790 V880 H30Z', shade);

        // Llama del bosque: copa extendida, ramas abiertas y racimos en flor.
        const crown = new Path2D('M-58 -53 Q-72 -64 -53 -72 Q-54 -84 -33 -83 Q-25 -96 -8 -90 Q9 -102 24 -89 Q45 -91 46 -78 Q64 -79 61 -68 Q76 -54 52 -51 Q45 -42 24 -47 Q16 -40 2 -46 Q-16 -38 -29 -47 Q-52 -42 -58 -53Z');
        function flameTree(x, y, scale, mirror, distant = false) {
            ctx.save();
            ctx.translate(x, y);
            ctx.scale(mirror ? -scale : scale, scale);
            const trunk = distant ? forest : shade;
            path('M-7 4 Q0 -22 -8 -35 L-44 -61 L-33 -60 L-10 -45 L-19 -72 L-12 -70 L0 -39 L9 -68 L15 -68 L8 -44 L39 -62 L46 -60 Q10 -40 5 -28 Q2 -10 8 4Z', trunk);
            ctx.fillStyle = distant ? forest : '#174e49';
            ctx.fill(crown);
            if (!distant) {
                path('M-60 -62 Q-68 -71 -47 -75 Q-39 -90 -18 -84 Q3 -100 18 -86 Q43 -92 46 -74 Q68 -74 59 -60 Q45 -65 34 -56 Q22 -62 8 -56 Q-8 -68 -26 -56 Q-40 -66 -60 -62Z', '#28735c');
                for (const [dx, dy, size] of [[-53,-69,.78],[-36,-79,1],[-14,-86,.9],[5,-91,1],[27,-84,1.1],
                    [47,-73,.9],[58,-61,.62],[-31,-62,.68],[-5,-70,1],[19,-64,.75],[36,-56,.6]]) {
                    ctx.save();
                    ctx.translate(dx, dy);
                    ctx.scale(size, size);
                    path('M0 6 Q-12 5 -14 -5 L-9 -4 Q-12 -12 -5 -10 Q-2 -20 3 -11 Q12 -16 10 -6 L15 -7 Q14 4 0 6Z', '#ee4428');
                    path('M0 2 Q-7 0 -8 -6 L-3 -4 L0 -11 L3 -5 L9 -8 Q7 0 0 2Z', '#ff962e');
                    ctx.restore();
                }
            }
            ctx.restore();
        }
        for (let i = 0; i < 22; i++) {
            flameTree(613 + 20 * i, 817 - i * 3.3, .16 + (i * 7 % 9) / 65, i % 2, true);
        }
        for (const [x, y, scale] of [[217,828,.54],[139,817,.83],[48,829,1.09],
            [812,840,.5],[891,826,.78],[1010,823,1.36]]) {
            flameTree(x, y, scale, x > 500);
        }
        ctx.translate(105, 12);
        path('M703 615 Q715 611 724 620 Q731 608 746 609 Q730 614 725 627 Q717 618 703 615 M762 599 Q771 597 778 603 Q783 595 793 595 Q784 598 779 609 Q771 602 762 599', shade);
        ctx.restore();
    }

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
        canvas.height = 908;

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
        box(32, 32, 1016, 844, 38, color('surface'), color('border-color'));
        drawValley(reminder);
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
