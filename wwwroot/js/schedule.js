(() => {
    const search = document.querySelector('#search');
    const rows = [...document.querySelectorAll('#schedule-rows tr')];
    const empty = document.querySelector('#schedule-no-results');
    const normalize = text => text.toLocaleLowerCase('es-CR').normalize('NFD').replace(/\p{Diacritic}/gu, '');

    search.addEventListener('input', () => {
        const query = normalize(search.value.trim());
        let matches = 0;
        for (const row of rows) {
            row.hidden = !normalize(row.textContent).includes(query);
            if (!row.hidden) matches++;
        }
        empty.hidden = matches > 0 || query.length === 0;
    });
})();
