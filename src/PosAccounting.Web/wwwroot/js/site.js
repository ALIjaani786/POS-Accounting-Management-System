// Confirm destructive actions: <form data-confirm="Are you sure?">
document.addEventListener('submit', e => {
    const msg = e.target.getAttribute('data-confirm');
    if (msg && !window.confirm(msg)) e.preventDefault();
});
