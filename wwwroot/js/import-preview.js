// The daily game import pages (Trivia, Photo Guess, RaceWord): the "Generate with AI" panel and the
// preview table whose ready rows can be edited or left out before Import
(function () {
    // ---- Generate with AI panel ----
    const aiForm = document.getElementById('aiForm');
    const aiButton = aiForm?.querySelector('.ai-generate');
    const aiButtonHtml = aiButton?.innerHTML;
    const loading = document.getElementById('aiLoading');

    // Coming back with the browser's Back button can show the cached page with the
    // loading screen still up; hide it and re-enable Generate
    window.addEventListener('pageshow', () => {
        if (loading) loading.hidden = true;
        if (aiButton) { aiButton.disabled = false; aiButton.innerHTML = aiButtonHtml; }
    });

    // The game dropdown opens that game's import page at its AI panel
    document.getElementById('aiGame')?.addEventListener('change', e => {
        const url = e.target.selectedOptions[0]?.dataset.url;
        if (url) location.href = url + '#ai';
    });

    if (aiForm) {
        aiForm.addEventListener('submit', () => {
            aiButton.disabled = true;
            aiButton.textContent = aiButton.dataset.busy || 'Writing…';
            if (loading) loading.hidden = false;
        });

        // − and + next to the number to write
        const count = document.getElementById('aiCount');
        aiForm.querySelectorAll('[data-step]').forEach(b => b.addEventListener('click', () => {
            const n = (parseInt(count.value, 10) || 0) + Number(b.dataset.step);
            count.value = Math.min(Number(count.max), Math.max(Number(count.min), n));
        }));

        // A topic idea fills the topic box; clicking the chosen one again clears it
        const topic = document.getElementById('aiTopic');
        const chips = aiForm.querySelectorAll('.ai-chip');
        if (topic) {
            const markChosen = () => chips.forEach(c =>
                c.classList.toggle('chosen', c.textContent.trim().toLowerCase() === topic.value.trim().toLowerCase()));
            chips.forEach(c => c.addEventListener('click', () => {
                topic.value = c.classList.contains('chosen') ? '' : c.textContent.trim();
                markChosen();
            }));
            topic.addEventListener('input', markChosen);
            markChosen();
        }
    }

    // After Preview, Generate or Import, scroll to the results (or the error) below the
    // forms. Opened at #ai (the division page's button or the game dropdown): show the AI panel.
    const target = document.getElementById('importResults') || document.querySelector('.division-store-message')
        || (location.hash === '#ai' ? document.getElementById('ai') : null);
    target?.scrollIntoView({ behavior: 'smooth', block: 'start' });
    if (target?.id === 'ai') {
        target.classList.add('ai-card-flash');
        (document.getElementById('aiTopic') || document.getElementById('aiCredit'))?.focus({ preventScroll: true });
    }

    // ---- Preview table ----
    // On Import, copy the edits in the ready rows into rowsJson and drop the unticked rows.
    // The server checks every row again, so an edit that breaks a row shows as an error.
    const form = document.querySelector('form[data-editable-import]');
    if (!form) return;
    const button = form.querySelector('button');
    const one = form.dataset.noun || 'row';
    const many = form.dataset.nounPlural || one + 's';
    const keeps = document.querySelectorAll('.trivia-import-keep');

    keeps.forEach(c => c.addEventListener('change', () => {
        c.closest('tr').classList.toggle('row-dropped', !c.checked);
        if (!button) return;
        const n = document.querySelectorAll('.trivia-import-keep:checked').length;
        button.disabled = n === 0;
        button.textContent = `Import ${n} ${n === 1 ? one : many}`;
    }));

    form.addEventListener('submit', () => {
        const input = form.querySelector('input[name="rowsJson"]');
        const rows = JSON.parse(input.value);
        const kept = [];
        document.querySelectorAll('tr[data-ready-index]:not([data-ready-index=""])').forEach(tr => {
            const keep = tr.querySelector('.trivia-import-keep');
            if (keep && !keep.checked) return;
            const row = rows[Number(tr.dataset.readyIndex)];
            if (!row) return;
            tr.querySelectorAll('[data-field]').forEach(cell => {
                row[cell.dataset.field] = cell.innerText.replace(/\s+/g, ' ').trim();
            });
            kept.push(row);
        });
        input.value = JSON.stringify(kept);
        if (button) {
            button.disabled = true;
            button.textContent = 'Importing…';
        }
    });
})();
