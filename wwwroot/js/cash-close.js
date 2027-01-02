(() => {
    const form = document.querySelector('#close-count-form');
    if (!form) return;
    let dirty = false;
    window.addEventListener('beforeunload', event => {
        if (dirty) event.preventDefault();
    });
    form.addEventListener('input', () => {
        dirty = true;
    });
    form.addEventListener('submit', () => { dirty = false; });
})();
