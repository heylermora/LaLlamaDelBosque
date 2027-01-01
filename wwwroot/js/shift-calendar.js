(() => {
    const form = document.querySelector('#calendar-copy-form');
    const calendar = document.querySelector('.shift-calendar');
    const start = form.elements.targetDate;
    const end = form.elements.endDate;
    const source = form.elements.sourceDate;
    const key = 'shift-copy-range';
    const dates = new Intl.DateTimeFormat('es-CR', { dateStyle: 'long', timeZone: 'UTC' });
    let active = start;

    function render() {
        const copying = Boolean(source.value);
        form.hidden = !copying;
        calendar.classList.toggle('is-pasting', copying);
        end.min = start.value;
        if (start.value && end.value < start.value) end.value = '';
        for (const field of [start, end]) field.classList.toggle('picking', active === field);
        for (const button of calendar.querySelectorAll('[data-paste-date]')) {
            const date = button.dataset.pasteDate;
            button.hidden = !copying;
            button.disabled = active === end && date < start.value;
            button.classList.toggle('range-edge', date === start.value || date === end.value);
            button.classList.toggle('in-range', !!start.value && start.value < date && date < end.value);
        }
        if (copying) {
            form.querySelector('[role=status]').textContent =
                'Copiando turnos del ' + dates.format(new Date(source.value)) +
                '. Elegí en el calendario la fecha ' + (active === start ? 'de inicio.' : 'final, si querés repetirlos varios días.');
        }
        try {
            if (copying) sessionStorage.setItem(key, JSON.stringify([source.value, start.value, end.value, active.name]));
            else sessionStorage.removeItem(key);
        } catch { /* El rango también funciona sin almacenamiento entre páginas. */ }
    }

    function reset(date = '') {
        source.value = date;
        start.value = end.value = '';
        active = start;
        render();
        if (date) start.focus();
    }

    for (const field of [start, end]) {
        field.addEventListener('focus', () => { active = field; render(); });
        field.addEventListener('change', () => {
            if (field === start && start.value) active = end;
            render();
        });
        field.addEventListener('click', () => { active = field; render(); });
    }
    form.addEventListener('submit', () => {
        try { sessionStorage.removeItem(key); } catch {}
    });
    document.querySelector('#calendar-cancel-copy').addEventListener('click', () => reset());
    calendar.addEventListener('click', event => {
        const copy = event.target.closest('[data-copy-date]');
        if (copy) return reset(copy.dataset.copyDate);
        const button = event.target.closest('.calendar-day')?.querySelector('[data-paste-date]');
        if (!source.value || !button || button.disabled) return;
        active.value = button.dataset.pasteDate;
        active = start.value ? end : start;
        render();
    });

    function restore() {
        try {
            const data = JSON.parse(sessionStorage.getItem(key));
            if (data) {
                source.value = data[0];
                start.value = data[1];
                end.value = data[2];
                active = data[3] === end.name ? end : start;
                return render();
            }
        } catch {}
        reset();
    }
    restore();
    window.addEventListener('pageshow', event => { if (event.persisted) restore(); });
})();
