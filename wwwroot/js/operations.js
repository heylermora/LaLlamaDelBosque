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
        const providerRows = [...document.querySelectorAll('#provider-rows tr')];
        const providerTotal = sumInputs('.provider-amount');
        const providerFrom = source => providerRows.reduce((total, row) =>
            total + (row.querySelector('[name=providerSources]').value === source
                ? toCents(row.querySelector('[name=providerAmounts]').value) : 0), 0);
        for (const row of providerRows) {
            row.querySelector('[name=providerReferences]').required =
                row.querySelector('[name=providerSources]').value === 'External';
        }
        const creditBalancesValid = updatePrizeBalances();
        const initialCash = fieldCents('initialCash');
        const cashReceived = fieldCents('cashReceived');
        const prizePayments = sumInputs('#prize-rows [name=prizeCash]');
        const countedCash = fieldCents('countedCash');
        const removed = fieldCents('cashRemoved');
        const finalCash = fieldCents('finalCash');
        const providerInitialCash = fieldCents('providerInitialCash');
        const providerFinalCash = fieldCents('providerFinalCash');
        const expectedCash = initialCash + cashReceived - prizePayments - fieldCents('bankDeposit') - providerFrom('MainCash');
        const expectedProviderCash = providerInitialCash - providerFrom('ProviderFund');

        document.querySelector('#sinpe-total').textContent = formatMoney(sinpeTotal / 100);
        document.querySelector('#summary-sinpe').textContent = formatMoney(sinpeTotal / 100);
        document.querySelector('#summary-card').textContent = formatMoney(cardTotal / 100);
        document.querySelector('#summary-prizes').textContent = formatMoney(prizePayments / 100);
        document.querySelector('#summary-external').textContent = formatMoney(providerFrom('External') / 100);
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
        const message = pending ? `Pagos por comprobar: ${pending}`
            : !rowsComplete ? 'Complete los campos requeridos'
            : !responsible ? 'Seleccione a la responsable'
            : !creditBalancesValid ? 'Revise los rebajos de deuda'
            : countedCash !== expectedCash || finalCash + removed !== countedCash || providerFinalCash !== expectedProviderCash ? 'El arqueo no cuadra'
            : 'Puede guardar el cierre';
        if (status.textContent !== message) status.textContent = message;
    }

    let rowSequence = 0;

    function createPaymentRow(prefix) {
        const row = document.createElement('tr');
        const key = `new-${Date.now()}-${++rowSequence}`;
        row.innerHTML = `
            <td>
                <input type="hidden" name="${prefix}Ids" value="${key}">
                <input class="form-control" name="${prefix}Titles" aria-label="Referencia del pago" required>
            </td>
            <td>
                <input class="form-control money-input" name="${prefix}Amounts" type="number"
                       min="0.01" step="0.01" inputmode="decimal" aria-label="Monto del pago" required>
            </td>
            <td class="text-center">
                <input class="form-check-input" name="${prefix}Verified" value="${key}" type="checkbox" aria-label="Comprobar este pago">
            </td>
            <td>
                <button type="button" class="btn btn-sm btn-outline-danger remove-row" title="Eliminar fila">
                    <span class="material-icons">delete</span>
                </button>
            </td>`;
        return row;
    }

    const normalizedName = name => name.trim().toLocaleLowerCase('es-CR').normalize('NFD').replace(/\p{Diacritic}/gu, '');

    function updatePrizeBalances() {
        const totals = new Map();
        let valid = true;
        for (const row of document.querySelectorAll('#prize-rows tr')) {
            const account = row.querySelector('[name=prizeClients]');
            const name = normalizedName(row.querySelector('[name=prizeNames]').value);
            const matches = [...account.options].filter(option =>
                option.value && name && Number(option.dataset.balance) > 0 && normalizedName(option.dataset.name) === name);
            const selected = account.value ? account.selectedOptions[0] : null;
            const alert = row.querySelector('.prize-debt');
            const amount = toCents(row.querySelector('[name=prizeOffsets]').value);
            if (selected) {
                const total = (totals.get(selected.value) ?? 0) + amount;
                totals.set(selected.value, total);
                valid &&= total <= Math.max(0, toCents(selected.dataset.available));
            } else if (amount > 0) {
                valid = false;
            }
            const message = selected ? `Saldo pendiente actual: ${formatMoney(selected.dataset.balance)}`
                : matches.length === 1 ? `Este cliente tiene saldo pendiente de ${formatMoney(matches[0].dataset.balance)}. Seleccione su cuenta para aplicar un rebajo.`
                : matches.length > 1 ? 'Hay varias cuentas con este nombre. Seleccione la cuenta correcta.'
                : amount > 0 ? 'Seleccione una cuenta antes de aplicar un rebajo.'
                : '';
            alert.hidden = !message;
            if (alert.textContent !== message) alert.textContent = message;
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

    document.addEventListener('click', event => {
        const confirmationButton = event.target.closest('[data-confirm]');
        if (confirmationButton && !window.confirm(confirmationButton.dataset.confirm)) {
            event.preventDefault();
            return;
        }

        const removeButton = event.target.closest('.remove-row');
        if (!removeButton) return;

        removeButton.closest('tr').remove();
        setDirty(true);
        recalculateSummary();
    });

    const changed = () => {
        setDirty(true);
        recalculateSummary();
    };
    cashForm.addEventListener('input', changed);
    cashForm.addEventListener('change', changed);
    cashForm.addEventListener('submit', () => setDirty(false));

    cashForm.addEventListener('invalid', event => {
        const row = event.target.closest('tr[hidden]');
        if (row) row.hidden = false;
    }, true);

    setDirty(cashForm.dataset.unsaved === 'true');
    recalculateSummary();
})();
