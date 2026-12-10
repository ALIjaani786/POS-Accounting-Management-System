// Confirm destructive actions: <form data-confirm="Are you sure?">
document.addEventListener('submit', e => {
    const msg = e.target.getAttribute('data-confirm');
    if (msg && !window.confirm(msg)) e.preventDefault();
});

// Antiforgery token for fetch() calls.
window.csrfToken = () => document.querySelector('input[name="__RequestVerificationToken"]')?.value;

window.money = v => Number(v || 0).toLocaleString('en-PK', { minimumFractionDigits: 2, maximumFractionDigits: 2 });

/**
 * Turns an <input> into a product search box. Typing shows matches from /Products/Search; pressing
 * Enter on an exact barcode or SKU picks it straight away, so barcode scanners work.
 * onPick(product) is called with the chosen product.
 */
window.productPicker = function (input, onPick, opts = {}) {
    const menu = document.createElement('div');
    menu.className = 'dropdown-menu w-100 shadow';
    menu.style.maxHeight = '320px';
    menu.style.overflowY = 'auto';
    input.parentElement.style.position = 'relative';
    input.parentElement.appendChild(menu);
    input.setAttribute('autocomplete', 'off');
    let items = [], active = -1, timer;

    const url = q => `/Products/Search?q=${encodeURIComponent(q)}` + (opts.warehouseId ? `&warehouseId=${opts.warehouseId()}` : '');
    const close = () => { menu.classList.remove('show'); active = -1; };
    const pick = p => { close(); input.value = ''; onPick(p); input.focus(); };
    const render = () => {
        menu.innerHTML = '';
        if (!items.length) { menu.innerHTML = '<span class="dropdown-item-text text-secondary small">No matching products</span>'; }
        items.forEach((p, i) => {
            const a = document.createElement('button');
            a.type = 'button';
            a.className = 'dropdown-item d-flex justify-content-between gap-3' + (i === active ? ' active' : '');
            a.innerHTML = `<span><strong></strong><br><small class="text-secondary"></small></span><span class="text-end"><span class="price"></span><br><small class="stock"></small></span>`;
            a.querySelector('strong').textContent = p.name;
            a.querySelector('small').textContent = `${p.sku}${p.barcode ? ' · ' + p.barcode : ''}`;
            a.querySelector('.price').textContent = money(opts.showCost ? (p.purchasePrice || p.averageCost) : p.sellingPrice);
            const s = a.querySelector('.stock');
            s.textContent = `${Number(p.stock)} ${p.unit} in stock`;
            s.className = 'stock ' + (p.stock > 0 ? 'text-secondary' : 'text-danger');
            a.addEventListener('mousedown', e => { e.preventDefault(); pick(p); });
            menu.appendChild(a);
        });
        menu.classList.add('show');
    };
    const search = async (q, exact) => {
        const res = await fetch(url(q));
        items = await res.json();
        if (exact) {
            const hit = items.find(p => p.barcode === q || p.sku.toLowerCase() === q.toLowerCase());
            if (hit) return pick(hit);
            if (items.length === 1) return pick(items[0]);
        }
        active = items.length ? 0 : -1;
        render();
    };
    input.addEventListener('input', () => {
        clearTimeout(timer);
        const q = input.value.trim();
        if (q.length < 1) return close();
        timer = setTimeout(() => search(q, false), 200);
    });
    input.addEventListener('keydown', e => {
        if (e.key === 'ArrowDown') { active = Math.min(active + 1, items.length - 1); render(); e.preventDefault(); }
        else if (e.key === 'ArrowUp') { active = Math.max(active - 1, 0); render(); e.preventDefault(); }
        else if (e.key === 'Escape') close();
        else if (e.key === 'Enter') {
            e.preventDefault();
            clearTimeout(timer);
            if (menu.classList.contains('show') && items[active]) pick(items[active]);
            else if (input.value.trim()) search(input.value.trim(), true);
        }
    });
    input.addEventListener('blur', () => setTimeout(close, 150));
};
