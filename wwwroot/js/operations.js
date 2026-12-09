(() => {
    const cashForm = document.querySelector('#cash-form');
    if (!cashForm) return;
    const card = document.querySelector('#card-record');
    const prizes = document.querySelector('#prize-rows');
    const formatMoney = value => new Intl.NumberFormat('es-CR', {
        style: 'currency', currency: 'CRC'
    }).format(Number(value) || 0);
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
        updatePrizeBalances();
    }

    let rowSequence = 0;

    function createPaymentRow(prefix) {
        const row = document.createElement('tr');
        const key = `new-${Date.now()}-${++rowSequence}`;
        row.className = 'cash-entry';
        row.innerHTML = `
            <td>
                <input type="hidden" name="${prefix}Ids" value="${key}">
                <input class="form-control" name="sinpeCustomers" list="sinpe-customers" aria-label="Cliente del SINPE">
            </td>
            <td><input class="form-control" name="${prefix}Titles" aria-label="Referencia del pago"></td>
            <td>
                <input class="form-control money-input" name="${prefix}Amounts" type="number"
                       min="0.01" step="0.01" inputmode="decimal" aria-label="Monto del pago" required>
            </td>
            <td class="text-center">
                <input class="form-check-input" name="${prefix}Verified" value="${key}" type="checkbox" aria-label="Comprobar este pago">
            </td>
            <td>
                <button type="button" class="btn btn-sm btn-primary save-entry" data-kind="Sinpe">Guardar SINPE</button>
                <button type="button" class="btn btn-sm btn-outline-danger remove-row">Quitar</button>
                <p class="small mb-0 entry-status" role="status">Sin guardar</p>
            </td>`;
        return row;
    }

    function updatePrizeBalances() {
        const totals = new Map();
        const prizeTotals = new Map();
        for (const row of document.querySelectorAll('#prize-rows tr')) {
            const account = row.querySelector('[name=prizeClients]');
            const selected = account.value && account.selectedOptions[0]?.dataset.balance !== undefined
                ? account.selectedOptions[0] : null;
            const alert = row.querySelector('.prize-debt');
            const amount = toCents(row.querySelector('[name=prizeOffsets]').value);
            const result = row.querySelector('[name=prizeAwards]').selectedOptions[0];
            if (result?.value) {
                const paid = ['Fund', 'External', 'Cash'].reduce((total, fund) =>
                    total + toCents(row.querySelector(`[name=prize${fund}]`).value), 0);
                prizeTotals.set(result.value, (prizeTotals.get(result.value) ?? 0) + paid + amount);
            }
            if (selected) {
                const total = (totals.get(selected.value) ?? 0) + amount;
                totals.set(selected.value, total);
            }
            const balance = Number(selected?.dataset.balance ?? 0);
            const message = selected
                ? balance > 0 ? `Saldo pendiente: ${formatMoney(balance)}` : 'Sin deuda pendiente'
                : amount > 0 ? 'Seleccione un cliente de la lista antes de aplicar un rebajo.'
                : '';
            alert.classList.toggle('text-warning-emphasis', balance > 0 || (!selected && amount > 0));
            alert.hidden = !message;
            if (alert.textContent !== message) alert.textContent = message;
        }
        for (const row of document.querySelectorAll('#prize-rows tr')) {
            const result = row.querySelector('[name=prizeAwards]').selectedOptions[0];
            const label = row.querySelector('.prize-available');
            if (!result?.value) { label.textContent = ''; continue; }
            const available = toCents(result.dataset.limit);
            const over = (prizeTotals.get(result.value) ?? 0) > available;
            label.classList.toggle('text-danger', over);
            const paid = ['Fund', 'External', 'Cash'].reduce((total, fund) =>
                total + toCents(row.querySelector(`[name=prize${fund}]`).value), 0);
            const offset = toCents(row.querySelector('[name=prizeOffsets]').value);
            const client = row.querySelector('[name=prizeClients]').selectedOptions[0];
            const usedByOtherRows = (prizeTotals.get(result.value) ?? 0) - paid - offset;
            const room = available - usedByOtherRows;
            const maxCash = Math.max(0, room - offset);
            const maxOffset = Math.max(0, Math.min(room - paid,
                toCents(client?.dataset.available) - ((totals.get(client?.value) ?? 0) - offset)));
            label.textContent = `Premio: ${formatMoney(result.dataset.total)} · Disponible: ${formatMoney(available / 100)} · Efectivo máx.: ${formatMoney(maxCash / 100)} · Rebajo máx.: ${formatMoney(maxOffset / 100)}${over ? ' · Excede el disponible' : ''}`;
        }
    }

    const dialog = document.querySelector('#cash-decision');
    const accountPicker = document.querySelector('#cash-decision-account');
    const normalize = name => name.trim().toLocaleLowerCase('es-CR').normalize('NFD').replace(/\p{Diacritic}/gu, '');

    function choose(title, message, options = [], amount = 0) {
        document.querySelector('#cash-decision-title').textContent = title;
        document.querySelector('#cash-decision-message').textContent = message;
        document.querySelector('#cash-decision-account-label').hidden = options.length < 2;
        accountPicker.replaceChildren(...options.map(option =>
            new Option(`${option.value} · saldo ${formatMoney(option.dataset.balance)}`, option.dataset.id)));
        const credit = dialog.querySelector('[value=credit]');
        const report = dialog.querySelector('[value=report]');
        const cancel = dialog.querySelector('[value=cancel]');
        cancel.textContent = options.length ? 'Cancelar' : 'Entendido';
        credit.hidden = report.hidden = options.length === 0;
        const refresh = () => {
            const option = options.find(item => item.dataset.id === accountPicker.value);
            credit.disabled = !option || toCents(option.dataset.balance) < amount;
        };
        accountPicker.onchange = refresh;
        refresh();
        for (const button of dialog.querySelectorAll('button'))
            button.onclick = () => dialog.close(button.value);
        dialog.returnValue = 'cancel';
        dialog.showModal();
        return new Promise(resolve => dialog.addEventListener('close', () =>
            resolve({ choice: dialog.returnValue, id: accountPicker.value }), { once: true }));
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
            cashForm.elements.revision.value = saved.revision;
            done(saved);
            track(section, false);
        } catch (error) {
            status.textContent = error.message || 'No se pudo guardar. Intente de nuevo.';
        } finally {
            for (const input of enabled)
                input.disabled = section.classList.contains('is-credited') && input.type === 'checkbox';
            inFlight = false;
            refresh();
        }
    }

    function fields() {
        return new URLSearchParams({
            shiftDate: cashForm.elements.shiftDate.value,
            scheduleId: cashForm.elements.scheduleId.value,
            revision: cashForm.elements.revision.value,
            __RequestVerificationToken: cashForm.elements.__RequestVerificationToken.value
        });
    }

    async function saveRow(row, kind) {
        const status = row.querySelector('.entry-status');
        const data = fields();
        if (kind === 'Sinpe') {
            const id = row.querySelector('[name=sinpeIds]').value;
            const customer = row.querySelector('[name=sinpeCustomers]').value.trim();
            const amount = row.querySelector('[name=sinpeAmounts]');
            const verified = row.querySelector('[name=sinpeVerified]').checked;
            if (!amount.reportValidity()) return;
            if (/^\d+$/.test(id)) data.set('id', id);
            data.set('customer', customer);
            data.set('reference', row.querySelector('[name=sinpeTitles]').value);
            data.set('amount', amount.value);
            data.set('verified', verified);
            const matches = [...document.querySelectorAll('#sinpe-customers option')]
                .filter(option => customer && normalize(customer) === normalize(option.value));
            if (matches.length) {
                const guidance = matches.length === 1 ? ` Saldo pendiente: ${formatMoney(matches[0].dataset.balance)}.` : '';
                const result = await choose('¿Este SINPE es un abono?',
                    'Guarde solo en Caja si es un pago distinto. Para abonarlo a la deuda, el SINPE debe estar comprobado y dentro del saldo.' + guidance,
                    matches, verified ? toCents(amount.value) : Number.MAX_SAFE_INTEGER);
                if (result.choice === 'cancel') return;
                if (result.choice === 'credit') data.set('creditClientId', result.id);
            }
        } else {
            for (const input of row.querySelectorAll('input')) {
                if (!input.reportValidity()) return;
                data.set(input.name, input.value);
            }
        }
        await save(kind === 'Sinpe' ? cashForm.dataset.saveSinpe : cashForm.dataset.saveProvider, data, row, status, saved => {
            if (kind === 'Sinpe') {
                row.querySelector('[name=sinpeIds]').value = saved.id;
                row.querySelector('[name=sinpeVerified]').value = saved.id;
                row.querySelector('[name=sinpeCustomers]').value = saved.customerName;
                row.id = `sinpe-${saved.id}`;
                if (saved.credited) {
                    row.classList.add('is-credited');
                    row.querySelector('.remove-row')?.remove();
                    row.querySelector('.save-entry')?.remove();
                    for (const input of row.querySelectorAll('input:not([type=checkbox])')) input.readOnly = true;
                    const option = [...document.querySelectorAll('#sinpe-customers option')]
                        .find(item => item.dataset.id === data.get('creditClientId'));
                    if (option) option.dataset.balance = saved.accountBalance;
                    for (const client of document.querySelectorAll(`select[name=prizeClients] option[value="${data.get('creditClientId')}"]`)) {
                        const delta = Number(client.dataset.balance) - saved.accountBalance;
                        client.dataset.balance = saved.accountBalance;
                        client.dataset.available = Math.max(0, Number(client.dataset.available) - delta);
                    }
                }
            } else {
                row.querySelector('[name=providerIds]').value = saved.id;
            }
            row.classList.add('is-saved');
            status.textContent = saved.credited ? 'Guardado y abonado a Créditos' : 'Guardado';
        });
    }

    document.querySelector('#save-card').addEventListener('click', () => {
        const amount = document.querySelector('#cardTotal');
        if (!amount.reportValidity()) return;
        const data = fields();
        data.set('cardTotal', amount.value);
        data.set('verified', document.querySelector('#cardVerified').checked);
        const status = document.querySelector('#card-status');
        save(cashForm.dataset.saveCard, data, card, status, () => { status.textContent = 'Guardado'; });
    });

    const prizeStatus = document.querySelector('#prize-status');
    document.querySelector('#save-prizes').addEventListener('click', () => {
        const data = fields();
        for (const input of prizes.querySelectorAll('input, select')) {
            if (!input.reportValidity()) return;
            data.append(input.name, input.value);
        }
        save(cashForm.dataset.savePrizes, data, prizes, prizeStatus, () => { prizeStatus.textContent = 'Premios guardados'; },
            prizes.closest('[aria-labelledby="prizes-heading"]'));
    });

    function markRow(row) {
        if (prizes.contains(row)) {
            track(prizes, true);
            prizeStatus.textContent = 'Cambios sin guardar';
        } else {
            track(row, true);
            row.classList.remove('is-saved');
            row.querySelector('.entry-status').textContent = 'Cambios sin guardar';
        }
    }

    document.querySelector('.add-payment').addEventListener('click', () => {
        const row = createPaymentRow('sinpe');
        document.querySelector('#sinpe-rows').append(row);
        markRow(row);
        row.querySelector('[name=sinpeCustomers]').focus();
        refresh();
    });

    for (const kind of ['provider', 'prize']) {
        document.querySelector(`#add-${kind}`).addEventListener('click', () => {
            const row = document.querySelector(`#${kind}-row-template`).content.firstElementChild.cloneNode(true);
            document.querySelector(`#${kind}-rows`).append(row);
            markRow(row);
            row.querySelector('input:not([type=hidden]), select')?.focus();
            refresh();
        });
    }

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
            if (prizes.contains(row)) {
                row.remove();
                track(prizes, true);
                prizeStatus.textContent = 'Cambios sin guardar. Guarde los premios para aplicar los cambios.';
                refresh();
                return;
            }
            const sinpe = row.querySelector('[name=sinpeIds]')?.value;
            const provider = row.querySelector('[name=providerIds]')?.value;
            if (!provider && !/^\d+$/.test(sinpe ?? '')) {
                row.remove();
                track(row, false);
                refresh();
                return;
            }
            if (!window.confirm('¿Quitar este movimiento guardado del turno?')) return;
            const data = fields();
            if (provider) data.set('providerId', provider);
            else data.set('sinpeId', sinpe);
            save(cashForm.dataset.delete, data, row, row.querySelector('.entry-status'), () => row.remove());
        }
    });

    function changed(event) {
        const row = event.target.closest('tr');
        if (row) markRow(row);
        else if (card.contains(event.target)) {
            track(card, true);
            document.querySelector('#card-status').textContent = 'Cambios sin guardar';
        }
        refresh();
    }
    cashForm.addEventListener('input', changed);
    cashForm.addEventListener('change', event => {
        changed(event);
        if (event.target.name !== 'prizeClients') return;
        const selected = event.target.selectedOptions[0];
        const balance = Number(selected?.dataset.balance ?? 0);
        if (balance > 0)
            choose('Este cliente tiene deuda', `Saldo pendiente: ${formatMoney(balance)}. Si corresponde, indique cuánto se rebaja del premio.`);
    });
    cashForm.addEventListener('submit', event => event.preventDefault());

    const tabs = [...document.querySelectorAll('[data-movement-tab]')];
    function show(section) {
        for (const panel of cashForm.querySelectorAll('[data-movement-panel]'))
            panel.hidden = panel.dataset.movementPanel !== section;
        for (const tab of tabs) {
            if (tab.dataset.movementTab === section) tab.setAttribute('aria-current', 'page');
            else tab.removeAttribute('aria-current');
        }
    }
    for (const tab of tabs) tab.addEventListener('click', () => show(tab.dataset.movementTab));
    show(cashForm.dataset.section);
    refresh();
})();
