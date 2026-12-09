(() => {
    const form = document.querySelector('#calendar-copy-form');
    const status = document.querySelector('#calendar-paste-status');
    const calendar = document.querySelector('.shift-calendar');
    const key = 'copied-shift-day';
    const dates = new Intl.DateTimeFormat('es-CR', { day: 'numeric', month: 'long', timeZone: 'UTC' });
    let source = sessionStorage.getItem(key);

    function setMode(date) {
        source = date;
        if (source) sessionStorage.setItem(key, source);
        else sessionStorage.removeItem(key);
        calendar.classList.toggle('is-pasting', Boolean(source));
        status.hidden = !source;
        if (source) status.querySelector('[role=status]').textContent =
            `Horarios del ${dates.format(new Date(source))} copiados. Elija la fecha donde quiere pegarlos.`;
        for (const button of calendar.querySelectorAll('[data-paste-date]')) {
            button.hidden = !source;
            button.disabled = button.dataset.pasteDate === source;
        }
    }

    setMode(source);
    document.querySelector('#calendar-cancel-copy').addEventListener('click', () => setMode(null));
    calendar.addEventListener('click', event => {
        const copy = event.target.closest('[data-copy-date]');
        if (copy) {
            setMode(copy.dataset.copyDate);
            status.querySelector('button').focus();
            return;
        }
        const paste = event.target.closest('[data-paste-date]');
        if (!paste || !source || paste.disabled) return;
        form.elements.sourceDate.value = source;
        form.elements.targetDate.value = paste.dataset.pasteDate;
        setMode(null);
        form.requestSubmit();
    });
})();
