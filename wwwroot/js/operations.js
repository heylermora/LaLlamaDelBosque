(() => {
    const form = document.querySelector('#entry');
    const history = document.querySelector('#history');
    const notice = document.querySelector('#notice');
    const error = form.querySelector('[role=alert]');
    const remove = form.querySelector('#delete');
    const cancel = form.querySelector('#cancel');
    const submit = form.querySelector('[type=submit]');
    const list = new URL(location.href);
    list.searchParams.set('section', 'lista');
    const ids = { sinpe: 'id', proveedores: 'providerIds', premios: 'prizeId' };
    const deleteIds = { sinpe: 'sinpeId', proveedores: 'providerId', premios: 'prizeId' };
    let active, original, clear, busy = false;

    function total() {
        const output = active.querySelector('[data-total]');
        if (!output) return;
        const inputs = [...active.querySelectorAll('[data-money]')];
        output.textContent = window.LlamaMoney.format(inputs.reduce((sum, i) => sum + Math.round(Number(i.value) * 100), 0) / 100);
    }
    function open(kind, fields = {}) {
        active = document.getElementById(kind);
        original = fields;
        const editing = fields[ids[kind]] != null;
        for (const panel of form.querySelectorAll('fieldset')) panel.hidden = panel.disabled = panel !== active;
        for (const [name, value] of Object.entries(fields)) {
            const input = form.elements.namedItem(name);
            input[input.type === 'checkbox' ? 'checked' : 'value'] = value ?? '';
            input.dispatchEvent(new Event('change'));
        }
        clear = window.shiftDraft(form, kind + '/' + (fields[ids[kind]] ?? 'new'));
        const details = active.querySelector('details');
        if (details) details.open = [...details.querySelectorAll('input')].some(i => i.value && i.value !== '0');
        total();
        remove.hidden = !editing;
        submit.textContent = editing ? 'Guardar cambios' : kind === 'sinpe' ? 'Guardar SINPE' : 'Guardar pago';
        history.hidden = true;
        form.hidden = false;
        const title = form.querySelector('h1');
        title.textContent = editing ? 'Corregir ' + (kind === 'sinpe' ? 'SINPE' : 'pago') : active.dataset.title;
        title.focus();
    }
    form.addEventListener('input', total);
    for (const button of history.querySelectorAll('[data-fields]'))
        button.onclick = () => open(button.dataset.kind, JSON.parse(button.dataset.fields));
    cancel.onclick = () => {
        clear();
        if (form.dataset.start === 'lista' || !remove.hidden) location.replace(list);
        else document.querySelector('.daily a').click();
    };

    async function send(url, data, message) {
        if (busy) return;
        busy = true;
        error.textContent = '';
        form.inert = true;
        try {
            const response = await fetch(url, { method: 'POST', body: data });
            if (response.redirected) throw Error('Volvé a iniciar sesión y abrí el turno para recuperar tu borrador.');
            if (!response.ok) throw Error(response.status === 400 || response.status === 409
                ? await response.text() : 'No se pudo guardar. Revisá si el turno sigue abierto.');
            await response.json();
            clear();
            notice.className = 'alert alert-success';
            notice.textContent = message;
            return true;
        } catch (e) {
            error.textContent = e.message || 'No se pudo guardar. Intentá de nuevo.';
            return false;
        } finally {
            busy = false;
            form.inert = false;
        }
    }
    function done() {
        form.hidden = true;
        const link = document.createElement('a');
        link.href = list;
        link.className = 'btn btn-light ms-2';
        link.textContent = 'Ver pagos y cobros';
        notice.append(link);
    }
    form.onsubmit = async event => {
        event.preventDefault();
        if (await send(active.dataset.url, new FormData(form), active.id === 'sinpe' ? 'SINPE guardado.' : 'Pago guardado.')) done();
    };
    remove.onclick = async () => {
        if (!confirm('¿Borrar este pago del turno?')) return;
        const kind = active.id;
        const data = new FormData(form);
        const id = ids[kind];
        data.set(deleteIds[kind], original[id]);
        if (!await send(form.action, data, 'Pago borrado.')) return;
        done();
        const undo = document.createElement('button');
        undo.className = 'btn btn-primary ms-2';
        undo.textContent = 'Deshacer';
        notice.append(undo);
        undo.onclick = async () => {
            const restore = new FormData(form);
            for (const [name, value] of Object.entries(original)) restore.set(name, name === id ? '' : value ?? '');
            if (await send(active.dataset.url, restore, 'Pago recuperado.')) done();
            else notice.append(error);
        };
    };
    if (Object.hasOwn(ids, form.dataset.start)) open(form.dataset.start);
    window.addEventListener('pageshow', e => { if (e.persisted) location.reload(); });
})();
