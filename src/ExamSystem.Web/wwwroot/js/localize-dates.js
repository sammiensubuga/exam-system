// Finds every element with a data-utc attribute (an ISO UTC string) and replaces its
// text with that same instant formatted in the viewer's own local time and locale.
// Used wherever a server-rendered date would otherwise show the server's clock
// (UTC on Azure) instead of the person actually looking at the page.
(function () {
    document.querySelectorAll('[data-utc]').forEach(function (el) {
        var d = new Date(el.getAttribute('data-utc'));
        if (isNaN(d.getTime())) return;
        el.textContent = d.toLocaleString(undefined, {
            year: 'numeric', month: 'short', day: 'numeric', hour: 'numeric', minute: '2-digit'
        });
    });
})();