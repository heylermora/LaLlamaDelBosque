(() => {
    const numberFormat = new Intl.NumberFormat('es-CR', {
        minimumFractionDigits: 0,
        maximumFractionDigits: 2,
        useGrouping: 'always'
    });

    function format(value) {
        const number = Number(value);
        const amount = Number.isFinite(number) ? number : 0;
        const parts = numberFormat.formatToParts(Math.abs(amount));
        const negative = amount < 0 && parts.some(part => ['integer', 'fraction'].includes(part.type) && /[1-9]/.test(part.value));
        if (parts.some(part => part.type === 'fraction')) {
            const fraction = parts.find(part => part.type === 'fraction');
            fraction.value = fraction.value.padEnd(2, '0');
        }
        const digits = parts.map(part => part.type === 'group' ? '.' : part.value).join('');
        return `${negative ? '−' : ''}₡${digits}`;
    }

    function parsePaste(value) {
        const text = value.trim().replace(/^([+-]?)₡\s*/, '$1');
        const compact = text.replace(/^\+/, '').replace(/[\u00a0\u202f]/g, ' ');
        const grouping = /^[+-]?\d{1,3}(?:\.\d{3})+(?:,\d{1,2})?$/;
        const spacedGrouping = /^[+-]?\d{1,3}(?: \d{3})+(?:,\d{1,2})?$/;
        if (grouping.test(compact)) return compact.replaceAll('.', '').replace(',', '.');
        if (spacedGrouping.test(compact)) return compact.replaceAll(' ', '').replace(',', '.');
        if (/^[+-]?\d+(?:[.,]\d{1,2})?$/.test(compact)) return compact.replace(',', '.');
        return null;
    }

    const selector = 'input[type="number"][data-money]';

    function enhance(input) {
        if (input.closest('.ds-money-field')) return;

        const field = document.createElement('span');
        field.className = 'ds-money-field';
        const display = document.createElement('span');
        display.className = 'ds-money-display';
        display.setAttribute('aria-hidden', 'true');
        const hadFocus = document.activeElement === input;
        input.before(field);
        field.append(input, display);
        if (hadFocus) input.focus({ preventScroll: true });

        function refresh() {
            display.textContent = input.value === '' ? '' : format(input.valueAsNumber);
            field.classList.toggle('ds-money-filled', display.textContent !== '');
        }

        input.inputMode = 'decimal';
        input.addEventListener('input', refresh);
        input.addEventListener('change', refresh);
        input.addEventListener('blur', refresh);
        input.form?.addEventListener('reset', () => requestAnimationFrame(refresh));
        input.addEventListener('paste', event => {
            if (input.readOnly || input.disabled || !event.clipboardData) return;
            const value = parsePaste(event.clipboardData.getData('text'));
            if (value === null) return;
            event.preventDefault();
            input.value = value;
            input.dispatchEvent(new Event('input', { bubbles: true }));
        });
        refresh();
    }

    function scan(root) {
        if (root.matches?.(selector)) enhance(root);
        root.querySelectorAll?.(selector).forEach(enhance);
    }

    window.LlamaMoney = { format };
    scan(document);
    new MutationObserver(records => {
        for (const record of records) {
            for (const node of record.addedNodes) {
                if (node.nodeType === Node.ELEMENT_NODE) scan(node);
            }
        }
    }).observe(document.body, { childList: true, subtree: true });
})();
