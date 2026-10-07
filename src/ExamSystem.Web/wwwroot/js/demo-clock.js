(function () {
    var el = document.getElementById('demo-clock');
    if (!el) return;

    var totalSeconds = 45 * 60;
    var remaining = totalSeconds;

    function render() {
        var m = Math.floor(remaining / 60);
        var s = remaining % 60;
        el.textContent = m + ':' + (s < 10 ? '0' : '') + s;
    }

    setInterval(function () {
        remaining -= 1;
        if (remaining < 0) remaining = totalSeconds; // loop, this is a demo, not a real clock
        render();
    }, 1000);
})();