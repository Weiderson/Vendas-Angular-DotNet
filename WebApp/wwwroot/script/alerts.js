document.addEventListener('click', function (event) {
    const button = event.target.closest('[data-hide-alert]');
    if (button) {
        button.closest('.alert').classList.add('d-none');
    }
});
