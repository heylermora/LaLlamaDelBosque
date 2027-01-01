// Keep unfinished work in this tab, separately for each shift and record.
window.shiftDraft = function(form, record) {
    const key = ['caja', form.dataset.day, form.dataset.shift, record].join('/');
    const status = form.querySelector('.draft');
    const controls = [...form.querySelectorAll('input:not([type=hidden])')].filter(i => !i.matches(':disabled'));
    const read = input => input.type === 'checkbox' ? input.checked : input.value;
    function save() {
        try {
            const values = Object.fromEntries(controls.map(i => [i.name, read(i)]));
            sessionStorage.setItem(key, JSON.stringify(values));
            status.textContent = 'Borrador guardado en esta pestaña.';
        } catch {
            status.textContent = 'No se pudo guardar el borrador. Mantené esta página abierta.';
        }
    }
    try {
        const values = JSON.parse(sessionStorage.getItem(key));
        if (values) {
            for (const input of controls) {
                if (!Object.hasOwn(values, input.name)) continue;
                input[input.type === 'checkbox' ? 'checked' : 'value'] = values[input.name];
                input.dispatchEvent(new Event('change'));
            }
            status.textContent = 'Recuperamos tu borrador. Revisalo antes de guardar.';
        }
    } catch { /* Storage may be disabled. */ }
    form.oninput = save;
    return () => {
        try { sessionStorage.removeItem(key); } catch { /* No stored copy. */ }
        form.oninput = null;
        status.textContent = '';
    };
};
