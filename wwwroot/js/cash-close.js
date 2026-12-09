(() => {
    const form = document.querySelector('#close-count-form');
    if (!form) return;
    const format = window.LlamaMoney.format;
    const cents = value => Math.round(Number(value) * 100);
    const amount = name => cents(form.elements[name].value);
    const entered = name => form.elements[name].value !== '';

    const initialNote = document.querySelector('#initial-cash-note');
    function compareInitialCash() {
        const previous = form.dataset.previousFinal;
        initialNote.hidden = !previous || !entered('initialCash');
        if (initialNote.hidden) return;
        const difference = amount('initialCash') - cents(previous);
        initialNote.classList.toggle('is-match', difference === 0);
        initialNote.querySelector('.material-icons').textContent = difference ? 'info_outline' : 'check';
        initialNote.querySelector('strong').textContent = difference
            ? `El turno anterior dejó ${format(previous)}.`
            : 'La caja calza con lo que dejó el turno anterior.';
        initialNote.querySelector('.cash-ledger-note-detail').textContent = difference
            ? `Hay ${format(Math.abs(difference) / 100)} ${difference > 0 ? 'más' : 'menos'} de lo que dejó el turno anterior.`
            : `El turno anterior dejó ${format(previous)}.`;
    }

    const allocation = document.querySelector('#cash-allocation');
    const fund = document.querySelector('#provider-fund-note');
    function updateTotals() {
        allocation.hidden = !entered('countedCash') || !entered('finalCash');
        if (!allocation.hidden) {
            const removed = amount('countedCash') - amount('finalCash');
            allocation.textContent = removed >= 0
                ? `Se guarda aparte: ${format(removed / 100)}.`
                : `Anotó ${format(-removed / 100)} más en Caja final de lo que contó en Efectivo.`;
        }

        fund.hidden = !entered('providerInitialCash');
        if (!fund.hidden) {
            const expected = amount('providerInitialCash') - cents(form.dataset.fundOut);
            const difference = amount('providerFinalCash') - expected;
            fund.textContent = `Según los pagos registrados, quedarían ${format(expected / 100)} en el fondo.`;
            if (entered('providerFinalCash') && difference) {
                fund.textContent += ` Contó ${format(Math.abs(difference) / 100)} ${difference > 0 ? 'más' : 'menos'}.`;
            }
        }
    }

    let dirty = false;
    window.addEventListener('beforeunload', event => {
        if (dirty) event.preventDefault();
    });
    form.elements.initialCash.addEventListener('blur', compareInitialCash);
    form.addEventListener('input', event => {
        dirty = true;
        if (event.target.name === 'initialCash') initialNote.hidden = true;
        else updateTotals();
    });
    form.addEventListener('submit', () => { dirty = false; });
    compareInitialCash();
    updateTotals();
})();
