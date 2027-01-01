(() => {
    const form = document.querySelector('#close-count-form');
    const steps = [...form.querySelectorAll('section')];
    const prev = form.querySelector('#prev');
    const next = form.querySelector('#next');
    const finish = form.querySelector('[type=submit]');
    const review = form.querySelector('#review');
    const allocation = form.querySelector('#cash-allocation');
    const format = window.LlamaMoney.format;
    let index = 0;
    window.shiftDraft(form, 'close');

    function update() {
        const { countedCash, finalCash } = form.elements;
        allocation.hidden = !countedCash.value || !finalCash.value;
        allocation.textContent = 'Se guarda aparte ' + format(Math.max(0, countedCash.value - finalCash.value));
    }
    function show(step) {
        index = step;
        const last = index === steps.length - 1;
        steps.forEach((panel, i) => panel.hidden = i !== index);
        prev.hidden = index === 0;
        next.hidden = last;
        finish.hidden = !last;
        form.querySelector('progress').value = index + 1;
        form.querySelector('#step-count').textContent = 'Paso ' + (index + 1) + ' de ' + steps.length;
        if (last) {
            review.replaceChildren();
            for (const input of form.querySelectorAll('[data-money]')) {
                const row = document.createElement('div');
                row.className = 'line';
                const value = document.createElement('strong');
                value.textContent = format(input.value || 0);
                const edit = document.createElement('button');
                edit.type = 'button';
                edit.className = 'btn btn-light';
                edit.textContent = 'Corregir';
                edit.onclick = () => { show(steps.indexOf(input.closest('section'))); input.focus(); };
                row.append(input.labels[0].textContent, value, edit);
                review.append(row);
            }
        }
        steps[index].querySelector('h1').focus();
    }
    prev.onclick = () => show(index - 1);
    next.onclick = () => {
        for (const input of steps[index].querySelectorAll('input')) if (!input.reportValidity()) return;
        show(index + 1);
    };
    form.onkeydown = e => {
        if (e.key === 'Enter' && e.target.matches('input')) { e.preventDefault(); next.click(); }
    };
    form.onsubmit = e => {
        if (finish.hidden) e.preventDefault();
        else finish.disabled = true;
    };
    form.addEventListener('input', update);
    update();
    show(0);
    window.addEventListener('pageshow', e => { if (e.persisted) location.reload(); });
})();
