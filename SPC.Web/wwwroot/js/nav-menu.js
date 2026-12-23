// Closes the mobile navigation menu after a click inside it, except on a branch chevron, which only
// expands or collapses its branch. Delegated on the document so it survives Blazor re-rendering.
document.addEventListener('click', function (event) {
    if (!(event.target instanceof Element)) {
        return;
    }

    if (!event.target.closest('.nav-scrollable') || event.target.closest('.nav-branch-chevron')) {
        return;
    }

    var toggler = document.querySelector('.navbar-toggler');
    if (toggler) {
        toggler.click();
    }
});
