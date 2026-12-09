(() => {
    const cashForm = document.querySelector('#cash-form');
    if (!cashForm) return;

    let dirty = false;
    const warnBeforeLeaving = event => {
        event.preventDefault();
        event.returnValue = '';
    };

    function setDirty(value) {
        if (value === dirty) return;
        dirty = value;
        if (dirty) window.addEventListener('beforeunload', warnBeforeLeaving);
        else window.removeEventListener('beforeunload', warnBeforeLeaving);
        document.querySelector('#cash-unsaved').hidden = !dirty;
    }

    const formatMoney = value => new Intl.NumberFormat('es-CR', {
        style: 'currency',
        currency: 'CRC',
        maximumFractionDigits: 2
    }).format(Number(value) || 0);

    const toCents = value => Math.round((Number(value) || 0) * 100);
    const sumInputs = selector => [...document.querySelectorAll(selector)]
        .reduce((total, input) => total + toCents(input.value), 0);
    const fieldCents = name => toCents(document.querySelector(`[name=${name}]`).value);

    function recalculateSummary() {
        const sinpeTotal = sumInputs('#sinpe-rows .money-input');
        const cardTotal = fieldCents('cardTotal');
        const providerFrom = fund => sumInputs(`#provider-rows [name=provider${fund}]`);
        const prizeFrom = fund => sumInputs(`#prize-rows [name=prize${fund}]`);
        const providerTotal = providerFrom('Fund') + providerFrom('External') + providerFrom('Cash');
        for (const kind of ['provider', 'prize']) {
            for (const row of document.querySelectorAll(`#${kind}-rows tr`)) {
                const needsReference = toCents(row.querySelector(`[name=${kind}External]`).value) > 0;
                row.querySelector(`[name=${kind}References]`).required = needsReference;
                row.querySelector('[data-external-reference]').hidden = !needsReference;
            }
        }
        const creditBalancesValid = updatePrizeBalances();
        const initialCash = fieldCents('initialCash');
        const cashReceived = fieldCents('cashReceived');
        const prizePayments = prizeFrom('Fund') + prizeFrom('External') + prizeFrom('Cash');
        const countedCash = fieldCents('countedCash');
        const removed = fieldCents('cashRemoved');
        const finalCash = fieldCents('finalCash');
        const providerInitialCash = fieldCents('providerInitialCash');
        const providerFinalCash = fieldCents('providerFinalCash');
        const expectedCash = initialCash + cashReceived - prizeFrom('Cash') - toCents(cashForm.dataset.historicalBankDeposit) - providerFrom('Cash');
        const expectedProviderCash = providerInitialCash - providerFrom('Fund') - prizeFrom('Fund');

        document.querySelector('#sinpe-total').textContent = formatMoney(sinpeTotal / 100);
        document.querySelector('#summary-sinpe').textContent = formatMoney(sinpeTotal / 100);
        document.querySelector('#summary-card').textContent = formatMoney(cardTotal / 100);
        document.querySelector('#summary-prizes').textContent = formatMoney(prizePayments / 100);
        document.querySelector('#summary-external').textContent = formatMoney((providerFrom('External') + prizeFrom('External')) / 100);
        document.querySelector('#summary-providers').textContent = formatMoney(providerTotal / 100);
        document.querySelector('#summary-expected').textContent = formatMoney(expectedCash / 100);
        document.querySelector('#summary-difference').textContent = formatMoney((countedCash - expectedCash) / 100);
        document.querySelector('#summary-allocation').textContent = formatMoney((countedCash - finalCash - removed) / 100);
        document.querySelector('#summary-provider-expected').textContent = formatMoney(expectedProviderCash / 100);
        document.querySelector('#summary-provider-difference').textContent = formatMoney((providerFinalCash - expectedProviderCash) / 100);

        document.querySelector('#sinpe-count').textContent = document.querySelectorAll('#sinpe-rows tr').length;
        const pending = document.querySelectorAll('#sinpe-rows input[type=checkbox]:not(:checked)').length
            + (cardTotal > 0 && !document.querySelector('#cardVerified').checked ? 1 : 0);
        const responsible = document.querySelector('#closedBy').value;
        const rowsComplete = [...document.querySelectorAll('#cash-form input:not([type=hidden])')]
            .every(input => input.validity.valid);
        const status = document.querySelector('#close-status');
        const message = pending ? `Cobros por comprobar: ${pending}`
            : !rowsComplete ? 'Complete los campos requeridos'
            : !responsible ? 'Seleccione a la responsable'
            : !creditBalancesValid ? 'Revise el saldo de los premios y los rebajos'
            : countedCash !== expectedCash || finalCash + removed !== countedCash || providerFinalCash !== expectedProviderCash ? 'El arqueo no cuadra'
            : 'Puede guardar el cierre';
        if (status.textContent !== message) status.textContent = message;
    }

    let rowSequence = 0;

    const isOpenClose = !cashForm.elements.closeId.value;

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
                ${isOpenClose ? '<button type="button" class="btn btn-sm btn-primary save-entry" data-kind="Sinpe">Guardar SINPE</button>' : ''}
                <button type="button" class="btn btn-sm btn-outline-danger remove-row">Quitar</button>
                <p class="small mb-0 entry-status" role="status">Sin guardar</p>
            </td>`;
        return row;
    }

    function updatePrizeBalances() {
        const totals = new Map();
        const prizeTotals = new Map();
        let valid = true;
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
                valid &&= total <= Math.max(0, toCents(selected.dataset.available));
            } else if (amount > 0) {
                valid = false;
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
            if (over) valid = false;
        }
        return valid;
    }

    document.querySelectorAll('.add-payment').forEach(button => {
        button.addEventListener('click', () => {
            const row = createPaymentRow(button.dataset.prefix);
            document.querySelector(`#${button.dataset.prefix}-rows`).append(row);
            row.querySelector('input:not([type=hidden])').focus();
            setDirty(true);
            recalculateSummary();
        });
    });

    for (const name of ['provider', 'prize']) {
        document.querySelector(`#add-${name}`).addEventListener('click', () => {
            const template = document.querySelector(`#${name}-row-template`);
            const row = template.content.firstElementChild.cloneNode(true);
            document.querySelector(`#${name}-rows`).append(row);
            row.querySelector('input').focus();
            setDirty(true);
            recalculateSummary();
        });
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

    async function saveEntry(button) {
        const row = button.closest('tr');
        const status = row.querySelector('.entry-status');
        const kind = button.dataset.kind;
        const data = new URLSearchParams({
            shiftDate: cashForm.elements.shiftDate.value,
            scheduleId: cashForm.elements.scheduleId.value,
            revision: cashForm.elements.revision.value,
            __RequestVerificationToken: cashForm.elements.__RequestVerificationToken.value
        });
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
                const message = verified
                    ? 'Abone a la deuda solo si el SINPE corresponde a esa cuenta. Si es otro pago, guárdelo en Caja.'
                    : 'Marque el SINPE como comprobado para abonarlo a una deuda. También puede guardarlo solo en Caja.';
                const balance = matches.length === 1 ? Number(matches[0].dataset.balance) : null;
                const guidance = balance === null ? ''
                    : ` Saldo pendiente: ${formatMoney(balance)}.${verified && toCents(amount.value) > toCents(balance)
                        ? ' El importe supera el saldo, por lo que solo se puede registrar en Caja.' : ''}`;
                const result = await choose('¿Este SINPE es un abono?', message + guidance, matches,
                    verified ? toCents(amount.value) : Number.MAX_SAFE_INTEGER);
                if (result.choice === 'cancel') return;
                if (result.choice === 'credit') data.set('creditClientId', result.id);
            }
        } else {
            for (const input of row.querySelectorAll('input, select')) {
                if (!input.reportValidity()) return;
                data.set(input.name, input.value);
            }
        }

        button.disabled = true;
        status.textContent = 'Guardando…';
        try {
            const response = await fetch(kind === 'Sinpe' ? cashForm.dataset.saveSinpe : cashForm.dataset.saveProvider, {
                method: 'POST', body: data
            });
            if (!response.ok) throw new Error(await response.text());
            const saved = await response.json();
            cashForm.elements.revision.value = saved.revision;
            if (kind === 'Sinpe') {
                row.querySelector('[name=sinpeIds]').value = saved.id;
                row.querySelector('[name=sinpeVerified]').value = saved.id;
                row.querySelector('[name=sinpeCustomers]').value = saved.customerName;
                if (saved.credited) {
                    row.classList.add('is-credited');
                    row.querySelector('.remove-row')?.remove();
                    for (const input of row.querySelectorAll('input:not([type=checkbox])')) input.readOnly = true;
                    button.remove();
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
            if (!cashForm.dataset.otherChanges && !document.querySelector('.cash-entry:not(.is-saved) .save-entry')) setDirty(false);
            recalculateSummary();
        } catch (error) {
            status.textContent = error.message || 'No se pudo guardar. Intente de nuevo.';
        } finally {
            button.disabled = false;
        }
    }

    document.addEventListener('click', event => {
        const confirmationButton = event.target.closest('[data-confirm]');
        if (confirmationButton && !window.confirm(confirmationButton.dataset.confirm)) {
            event.preventDefault();
            return;
        }

        const fund = event.target.closest('[data-add-fund]');
        if (fund) {
            const field = fund.closest('tr').querySelector(`[data-fund="${fund.dataset.addFund}"]`);
            field.hidden = false;
            fund.hidden = true;
            field.querySelector('input').focus();
            return;
        }

        const saveButton = event.target.closest('.save-entry');
        if (saveButton) { saveEntry(saveButton); return; }

        const removeButton = event.target.closest('.remove-row');
        if (!removeButton) return;

        cashForm.dataset.otherChanges = 'true';
        removeButton.closest('tr').remove();
        setDirty(true);
        recalculateSummary();
    });

    const changed = event => {
        if (event.target.id === 'closedBy') return;
        const row = event.target.closest('tr');
        if (row?.querySelector('.save-entry')) {
            row.classList.remove('is-saved');
            row.querySelector('.entry-status').textContent = 'Cambios sin guardar';
        } else {
            cashForm.dataset.otherChanges = 'true';
        }
        setDirty(true);
        recalculateSummary();
    };
    cashForm.addEventListener('input', changed);
    cashForm.addEventListener('change', event => {
        changed(event);
        if (event.target.name !== 'prizeClients') return;
        const selected = event.target.selectedOptions[0];
        const balance = Number(selected?.dataset.balance ?? 0);
        if (balance > 0) {
            const result = event.target.closest('tr').querySelector('[name=prizeAwards]').selectedOptions[0];
            const limit = result?.value ? ` Premio disponible: ${formatMoney(result.dataset.limit)}.` : '';
            choose('Este cliente tiene deuda',
                `Saldo pendiente: ${formatMoney(balance)}.${limit} Puede indicar cuánto se rebaja. El efectivo y el rebajo juntos no pueden superar el premio.`);
        }
    });
    const responsible = document.querySelector('#closedBy');
    const switchShift = document.querySelector('#switch-shift');
    const finish = document.querySelector('#submit-close');
    function syncResponsible() {
        const changed = responsible.value !== responsible.dataset.original;
        switchShift.hidden = !changed || !responsible.value;
        finish.disabled = changed;
    }
    responsible.addEventListener('change', syncResponsible);
    syncResponsible();
    cashForm.addEventListener('submit', event => {
        if (event.submitter === switchShift && dirty &&
            !window.confirm('Los cambios sin guardar se descartarán. Los pagos guardados quedarán en el turno actual. ¿Abrir el otro turno?')) {
            event.preventDefault();
            return;
        }
        setDirty(false);
    });

    const panels = [...cashForm.querySelectorAll('[data-step-panel]')];
    const tabs = [...document.querySelectorAll('.cash-steps [data-cash-step]')];
    let current = 0;
    function showStep(index, focus = false) {
        current = index;
        for (const [i, panel] of panels.entries()) panel.hidden = i !== index;
        for (const [i, tab] of tabs.entries()) {
            tab.classList.toggle('is-visited', i < index);
            if (i === index) tab.setAttribute('aria-current', 'step');
            else tab.removeAttribute('aria-current');
        }
        if (focus) {
            panels[index].querySelector('h2').tabIndex = -1;
            panels[index].querySelector('h2').focus({ preventScroll: true });
            panels[index].scrollIntoView({ block: 'start' });
        }
    }

    document.addEventListener('click', event => {
        const control = event.target.closest('[data-cash-step]');
        if (!control) return;
        showStep(Number(control.dataset.cashStep), true);
    });
    showStep(Number(cashForm.dataset.initialStep) || 0);

    let revealingInvalid = false;
    cashForm.addEventListener('invalid', event => {
        const panel = event.target.closest('[data-step-panel]');
        if (!revealingInvalid && panel) {
            revealingInvalid = true;
            if (Number(panel.dataset.stepPanel) !== current) showStep(Number(panel.dataset.stepPanel));
            queueMicrotask(() => { revealingInvalid = false; });
        }
        const row = event.target.closest('tr[hidden]');
        if (row) row.hidden = false;
    }, true);

    setDirty(cashForm.dataset.unsaved === 'true');
    recalculateSummary();
})();
