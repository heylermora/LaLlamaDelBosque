(() => {
    const form = document.querySelector('#close-count-form');
    if (!form) return;
    const money = new Intl.NumberFormat('es-CR', { style: 'currency', currency: 'CRC' });
    const cents = value => Math.round((Number(value) || 0) * 100);
    const amount = name => cents(form.elements[name].value);

    function update() {
        const expected = amount('initialCash') + amount('cashReceived') - cents(form.dataset.cashOut);
        const difference = amount('countedCash') - expected;
        const allocation = amount('countedCash') - amount('finalCash') - amount('cashRemoved');
        const fundExpected = amount('providerInitialCash') - cents(form.dataset.fundOut);
        const fundDifference = amount('providerFinalCash') - fundExpected;
        const figures = {
            'summary-expected': expected, 'summary-difference': difference, 'summary-allocation': allocation,
            'summary-provider-expected': fundExpected, 'summary-provider-difference': fundDifference
        };
        for (const [id, value] of Object.entries(figures))
            document.getElementById(id).textContent = money.format(value / 100);

        document.querySelector('#close-status').textContent = form.elements.countedCash.value === ''
            ? 'Ingrese el efectivo total contado para comprobar el cierre.'
            : difference || allocation || fundDifference ? 'El arqueo no cuadra.' : 'El arqueo cuadra.';
    }

    let dirty = false;
    window.addEventListener('beforeunload', event => {
        if (dirty) event.preventDefault();
    });
    form.addEventListener('input', () => { dirty = true; update(); });
    form.addEventListener('submit', () => { dirty = false; });
    update();
})();
