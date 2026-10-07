(function () {
    var el = document.getElementById('greeting-period');
    if (!el) return;
    var h = new Date().getHours();
    el.textContent = h < 12 ? 'Good morning' : h < 18 ? 'Good afternoon' : 'Good evening';
})();