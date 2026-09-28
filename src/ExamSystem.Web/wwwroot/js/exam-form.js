(function () {
    var startEl = document.getElementById('StartsAt');
    var endEl = document.getElementById('EndsAt');
    var durEl = document.getElementById('DurationMinutes');
    if (!startEl || !endEl || !durEl) return;

    function pad(n) { return n < 10 ? '0' + n : '' + n; }

    // Build a datetime-local value from LOCAL parts. toISOString() would shift to UTC.
    function toLocalValue(d) {
        return d.getFullYear() + '-' + pad(d.getMonth() + 1) + '-' + pad(d.getDate()) +
               'T' + pad(d.getHours()) + ':' + pad(d.getMinutes());
    }

    // Once the teacher edits "Ends at" by hand, stop overwriting it.
    // Also true on the Edit page if the saved window is already wider than the duration.
    var endsEditedByHand = false;
    var s0 = new Date(startEl.value);
    var e0 = new Date(endEl.value);
    var d0 = parseInt(durEl.value, 10);
    if (!isNaN(s0.getTime()) && !isNaN(e0.getTime()) && !isNaN(d0) && (e0 - s0) / 60000 > d0) {
        endsEditedByHand = true;
    }

    function sync() {
        if (endsEditedByHand) return;
        var start = new Date(startEl.value);
        var dur = parseInt(durEl.value, 10);
        if (isNaN(start.getTime()) || isNaN(dur) || dur < 1) return;
        endEl.value = toLocalValue(new Date(start.getTime() + dur * 60000));
    }

    startEl.addEventListener('change', sync);
    durEl.addEventListener('input', sync);
    endEl.addEventListener('input', function () { endsEditedByHand = true; });
})();