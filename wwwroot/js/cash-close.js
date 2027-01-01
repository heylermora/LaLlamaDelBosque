(() => {
    const form = document.querySelector('#close-count-form');
    if (!form) return;
    const format = window.LlamaMoney.format;
    const cents = value => Math.round(Number(value) * 100);
    const amount = name => cents(form.elements[name].value);
    const entered = name => form.elements[name].value !== '';

    const allocation = document.querySelector('#cash-allocation');
    function updateTotals() {
        allocation.hidden = !entered('countedCash') || !entered('finalCash');
        if (!allocation.hidden) {
            const removed = amount('countedCash') - amount('finalCash');
            allocation.textContent = `Se guarda aparte: ${format(Math.max(0, removed) / 100)}.`;
        }
    }

    let dirty = false;
    window.addEventListener('beforeunload', event => {
        if (dirty) event.preventDefault();
    });
    form.addEventListener('input', () => {
        dirty = true;
        updateTotals();
    });
    form.addEventListener('submit', () => { dirty = false; });
    updateTotals();
})();
