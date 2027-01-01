(() => {
    const cashForm = document.querySelector('#cash-form');
    if (!cashForm) return;
    const formatMoney = window.LlamaMoney.format;
    const toCents = value => Math.round((Number(value) || 0) * 100);
    const dirty = new Set();
    let inFlight = false;

    function track(section, value) {
        if (value) dirty.add(section);
        else dirty.delete(section);
        document.querySelector('#cash-unsaved').hidden = dirty.size === 0;
    }

    window.addEventListener('beforeunload', event => {
        if (dirty.size || inFlight) event.preventDefault();
    });

    function refresh() {
        const sinpes = [...document.querySelectorAll('#sinpe-rows tr')];
        document.querySelector('#sinpe-count').textContent = sinpes.length;
        document.querySelector('#sinpe-total').textContent = formatMoney(sinpes.reduce((sum, row) =>
            sum + toCents(row.querySelector('[name=sinpeAmounts]').value), 0) / 100);
        for (const kind of ['provider', 'prize']) {
            for (const row of document.querySelectorAll(`#${kind}-rows tr`)) {
                const external = toCents(row.querySelector(`[name=${kind}External]`).value) > 0;
                row.querySelector(`[name=${kind}References]`).required = external;
                row.querySelector('[data-external-reference]').hidden = !external;
            }
        }
    }

    let rowSequence = 0;

    function createPaymentRow() {
        const row = document.createElement('tr');
        const key = `new-${Date.now()}-${++rowSequence}`;
        row.className = 'cash-entry';
        row.innerHTML = `
            <td data-label="Cliente">
                <input type="hidden" name="sinpeIds" value="${key}">
                <input class="form-control" name="sinpeCustomers" aria-label="Cliente del SINPE" required>
            </td>
            <td data-label="Monto">
                <input class="form-control money-input" name="sinpeAmounts" type="number" data-money
                       min="0.01" step="0.01" inputmode="decimal" aria-label="Monto del pago" required>
            </td>
            <td class="sinpe-check" data-label="Comprobado">
                <input class="form-check-input" name="sinpeVerified" value="${key}" type="checkbox" aria-label="Comprobar este pago">
            </td>
            <td class="cash-row-actions">
                <div class="cash-entry-toolbar">
                    <p class="entry-status" role="status">Sin guardar</p>
                    <button type="button" class="btn btn-sm btn-primary save-entry" data-kind="Sinpe" aria-label="Guardar SINPE">Guardar</button>
                    <button type="button" class="btn btn-sm btn-outline-danger remove-row" aria-label="Quitar SINPE">Quitar</button>
                </div>
            </td>`;
        return row;
    }

    async function save(url, data, section, status, done, controls = section) {
        if (inFlight) { status.textContent = 'Espere a que termine el guardado actual.'; return; }
        inFlight = true;
        status.textContent = 'Guardando…';
        const enabled = [...controls.querySelectorAll('button, input, select')].filter(input => !input.disabled);
        for (const input of enabled) input.disabled = true;
        try {
            const response = await fetch(url, { method: 'POST', body: data });
            if (!response.ok) throw new Error(await response.text());
            const saved = await response.json();
            done(saved);
            track(section, false);
        } catch (error) {
            status.textContent = error.message || 'No se pudo guardar. Intente de nuevo.';
        } finally {
            for (const input of enabled)
                input.disabled = false;
            inFlight = false;
            refresh();
        }
    }

    function fields() {
        return new URLSearchParams({
            shiftDate: cashForm.elements.shiftDate.value,
            scheduleId: cashForm.elements.scheduleId.value,
            __RequestVerificationToken: cashForm.elements.__RequestVerificationToken.value
        });
    }

    async function saveRow(row, kind) {
        const status = row.querySelector('.entry-status');
        const data = fields();
        if (kind === 'Sinpe') {
            if (!row.querySelector('[name=sinpeCustomers]').reportValidity()) return;
            const id = row.querySelector('[name=sinpeIds]').value;
            const customer = row.querySelector('[name=sinpeCustomers]').value.trim();
            const amount = row.querySelector('[name=sinpeAmounts]');
            const verified = row.querySelector('[name=sinpeVerified]').checked;
            if (!amount.reportValidity()) return;
            if (/^\d+$/.test(id)) data.set('id', id);
            data.set('customer', customer);
            data.set('amount', amount.value);
            data.set('verified', verified);
        } else {
            for (const input of row.querySelectorAll('input[name], select[name]')) {
                if (!input.reportValidity()) return;
                data.set(input.name, input.value);
            }
        }
        const url = { Sinpe: cashForm.dataset.saveSinpe, Provider: cashForm.dataset.saveProvider, Prize: cashForm.dataset.savePrizes };
        await save(url[kind], data, row, status, saved => {
            if (kind === 'Sinpe') {
                row.querySelector('[name=sinpeIds]').value = saved.id;
                row.querySelector('[name=sinpeVerified]').value = saved.id;
                row.querySelector('[name=sinpeCustomers]').value = saved.customerName;
                row.id = `sinpe-${saved.id}`;
            } else {
                row.querySelector(kind === 'Prize' ? '[name=prizeId]' : '[name=providerIds]').value = saved.id;
            }
            row.classList.add('is-saved');
            status.textContent = "Guardado";
        });
    }

    function markRow(row) {
        track(row, true);
        row.classList.remove('is-saved');
        row.querySelector('.entry-status').textContent = 'Sin guardar';
    }

    function addEntry(kind, markUnsaved = true) {
        const row = kind === 'sinpe' ? createPaymentRow()
            : document.querySelector(`#${kind}-row-template`).content.firstElementChild.cloneNode(true);
        document.querySelector(`#${kind}-rows`).append(row);
        if (markUnsaved) markRow(row);
        row.querySelector('input:not([type=hidden]), select')?.focus();
        refresh();
    }

    document.querySelector('.add-payment').addEventListener('click', () => addEntry('sinpe'));
    for (const kind of ['provider', 'prize'])
        document.querySelector(`#add-${kind}`).addEventListener('click', () => addEntry(kind));

    cashForm.addEventListener('click', event => {
        const fund = event.target.closest('[data-add-fund]');
        const button = event.target.closest('.save-entry');
        const remove = event.target.closest('.remove-row');
        const row = event.target.closest('tr');
        if (fund) {
            const label = row.querySelector(`[data-fund="${fund.dataset.addFund}"]`);
            label.hidden = false;
            fund.hidden = true;
            label.querySelector('input').focus();
        } else if (button) {
            saveRow(row, button.dataset.kind);
        } else if (remove && row) {
            const sinpe = row.querySelector('[name=sinpeIds]')?.value;
            const provider = row.querySelector('[name=providerIds]')?.value;
            const prize = row.querySelector('[name=prizeId]')?.value;
            if (!provider && !prize && !/^\d+$/.test(sinpe ?? '')) {
                row.remove();
                track(row, false);
                refresh();
                return;
            }
            if (!window.confirm('¿Quitar este movimiento guardado del turno?')) return;
            const data = fields();
            if (provider) data.set('providerId', provider);
            else if (prize) data.set('prizeId', prize);
            else data.set('sinpeId', sinpe);
            save(cashForm.dataset.delete, data, row, row.querySelector('.entry-status'), () => row.remove());
        }
    });

    function changed(event) {
        const row = event.target.closest('tr');
        if (row) markRow(row);
        refresh();
    }
    cashForm.addEventListener("input", changed);
    cashForm.addEventListener("change", changed);
    cashForm.addEventListener('submit', event => event.preventDefault());

    const tabs = [...document.querySelectorAll('[data-movement-tab]')];
    function show(section) {
        document.querySelector('#movement-title').textContent = ['Registrar SINPE', 'Pagar proveedor', 'Pagar premio'][Number(section)];
        for (const panel of cashForm.querySelectorAll('[data-movement-panel]'))
            panel.hidden = panel.dataset.movementPanel !== section;
        for (const tab of tabs) {
            if (tab.dataset.movementTab === section) tab.setAttribute('aria-current', 'page');
            else tab.removeAttribute('aria-current');
        }
    }
    for (const tab of tabs) tab.addEventListener('click', () => show(tab.dataset.movementTab));
    show(cashForm.dataset.section);
    const quick = cashForm.dataset.quickEntry;
    if (['sinpe', 'provider', 'prize'].includes(quick) && !document.querySelector(`#add-${quick}:disabled`)) {
        addEntry(quick, false);
    } else {
        refresh();
    }
})();
