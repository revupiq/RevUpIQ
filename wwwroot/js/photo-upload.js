// Photo Guess "Generate with AI": pick or drop photos, add a hint if you like, and send them
// with the form. Photos are shrunk here first, so large originals upload quickly.
(function () {
    const zone = document.getElementById('photoDrop');
    if (!zone) return;

    const form = document.getElementById('aiForm');
    const picker = document.getElementById('photoPicker');
    const upload = document.getElementById('photoFiles');
    const list = document.getElementById('photoCards');
    const template = document.getElementById('photoCard');
    const message = document.getElementById('photoMessage');
    const counter = document.getElementById('photoCounter');
    const max = Number(zone.dataset.max);
    const MAX_SIDE = 1600;
    const MAX_BYTES = 900_000;
    const files = new Map();   // card -> the shrunk photo, for photos not on the server yet
    let working = 0;

    const cards = () => [...list.querySelectorAll('.photo-card')];
    const say = text => { message.textContent = text; message.hidden = !text; };

    function refresh() {
        const n = cards().length;
        counter.textContent = n === 0 ? '' : `${n} of ${max} photos`;
        zone.classList.toggle('compact', n > 0);
        form.querySelector('.ai-generate').disabled = working > 0;
    }

    // "Billy_Drake - Macon 1994.jpg" fills in the hint; camera names (IMG_1234) and codes don't
    function hintFrom(fileName) {
        const name = fileName.replace(/\.[^.]+$/, '').replace(/_/g, ' ').replace(/\s+/g, ' ').trim();
        const isName = /^\p{L}[\p{L}.'’-]+\s+\p{L}{2,}/u.test(name)
            && !/^(img|dsc|dscn|dscf|image|photo|pic|picture|screenshot|screen|scan|untitled|copy|download|whatsapp)\b/i.test(name);
        return isName ? name.replace(/\s*\(\d+\)$/, '') : '';
    }

    // A JPEG of at most MAX_SIDE pixels, turned the right way up
    async function shrink(file) {
        const url = URL.createObjectURL(file);
        try {
            const img = new Image();
            img.src = url;
            await img.decode();
            const scale = Math.min(1, MAX_SIDE / Math.max(img.naturalWidth, img.naturalHeight));
            const canvas = document.createElement('canvas');
            canvas.width = Math.max(1, Math.round(img.naturalWidth * scale));
            canvas.height = Math.max(1, Math.round(img.naturalHeight * scale));
            const ctx = canvas.getContext('2d');
            ctx.fillStyle = '#fff';
            ctx.fillRect(0, 0, canvas.width, canvas.height);
            ctx.drawImage(img, 0, 0, canvas.width, canvas.height);
            // All the photos go to the AI in one request with a size limit
            let blob, quality = 0.9;
            do {
                quality -= 0.1;
                blob = await new Promise(done => canvas.toBlob(done, 'image/jpeg', quality));
            } while (blob && blob.size > MAX_BYTES && quality > 0.45);
            if (!blob) throw new Error('empty');
            return new File([blob], 'photo.jpg', { type: 'image/jpeg' });
        } finally {
            URL.revokeObjectURL(url);
        }
    }

    async function add(chosen) {
        say('');
        const room = max - cards().length;
        const problems = [];
        if (chosen.length > room) problems.push(`Up to ${max} photos at a time; the extra ones weren't added.`);

        await Promise.all(chosen.slice(0, Math.max(0, room)).map(async file => {
            const card = template.content.firstElementChild.cloneNode(true);
            card.querySelector('[name="hints"]').value = hintFrom(file.name);
            card.classList.add('loading');
            list.append(card);
            working++;
            refresh();
            try {
                const small = await shrink(file);
                files.set(card, small);
                card.querySelector('img').src = URL.createObjectURL(small);
                card.classList.remove('loading');
            } catch {
                card.remove();
                problems.push(`"${file.name}" couldn't be opened. Use a JPG, PNG or WebP image.`);
            } finally {
                working--;
                refresh();
            }
        }));
        say(problems.join(' '));
    }

    picker.addEventListener('change', () => {
        add([...picker.files]);
        picker.value = '';
    });

    ['dragenter', 'dragover'].forEach(t => zone.addEventListener(t, e => {
        e.preventDefault();
        zone.classList.add('over');
    }));
    ['dragleave', 'drop'].forEach(t => zone.addEventListener(t, e => {
        e.preventDefault();
        if (t === 'drop' || !zone.contains(e.relatedTarget)) zone.classList.remove('over');
    }));
    zone.addEventListener('drop', e => add([...e.dataTransfer.files]));
    // A photo dropped beside the box would otherwise replace the page
    ['dragover', 'drop'].forEach(t => window.addEventListener(t, e => e.preventDefault()));

    list.addEventListener('click', e => {
        const card = e.target.closest('.photo-remove')?.closest('.photo-card');
        if (!card) return;
        files.delete(card);
        card.remove();
        say('');
        refresh();
    });

    // Runs before import-preview.js shows the loading screen
    form.addEventListener('submit', e => {
        if (cards().length === 0) {
            e.preventDefault();
            e.stopImmediatePropagation();
            say('Add at least one photo first.');
            zone.scrollIntoView({ behavior: 'smooth', block: 'center' });
            return;
        }
        const data = new DataTransfer();
        cards().forEach(c => { if (files.has(c)) data.items.add(files.get(c)); });
        upload.files = data.files;
    });

    refresh();
})();
