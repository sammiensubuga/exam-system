(function () {
    var startEl = document.getElementById('StartsAt');
    var endEl = document.getElementById('EndsAt');
    var durEl = document.getElementById('DurationMinutes');
    var startUtcEl = document.getElementById('StartsAtUtc');
    var endUtcEl = document.getElementById('EndsAtUtc');
    if (!startEl || !endEl || !durEl) return;

    function pad(n) { return n < 10 ? '0' + n : '' + n; }

    // Build a datetime-local value from LOCAL parts. toISOString() would shift to UTC.
    function toLocalValue(d) {
        return d.getFullYear() + '-' + pad(d.getMonth() + 1) + '-' + pad(d.getDate()) +
               'T' + pad(d.getHours()) + ':' + pad(d.getMinutes());
    }

    // Edit page: the server rendered StartsAtUtc/EndsAtUtc as real ISO-with-Z values from
    // the database. Convert those to this browser's local time for the visible inputs.
    // Create page: those hidden fields start empty, so skip this — see the block below.
    var isEdit = !!(startUtcEl && startUtcEl.value) || !!(endUtcEl && endUtcEl.value);

    if (isEdit) {
        if (startUtcEl && startUtcEl.value) {
            var sUtc = new Date(startUtcEl.value);
            if (!isNaN(sUtc.getTime())) startEl.value = toLocalValue(sUtc);
        }
        if (endUtcEl && endUtcEl.value) {
            var eUtc = new Date(endUtcEl.value);
            if (!isNaN(eUtc.getTime())) endEl.value = toLocalValue(eUtc);
        }
    } else {
        // Create page: the server's default (DateTime.Now) was computed on the server's
        // own clock, which on Azure is UTC — use the browser's own "now" instead.
        var now = new Date();
        var dur = parseInt(durEl.value, 10) || 60;
        startEl.value = toLocalValue(now);
        endEl.value = toLocalValue(new Date(now.getTime() + dur * 60000));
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

    // Keeps the hidden UTC carriers in sync with whatever the visible local inputs
    // currently show. Deliberately NOT tied to the form's 'submit' event: jQuery's
    // unobtrusive validation submits via the native form.submit() method once validation
    // passes, and that method does not fire a 'submit' event at all — so a submit-time-only
    // handler would silently never run. Updating continuously on every change sidesteps
    // that entirely; whatever is showing is always what gets posted.
    function updateHiddenUtc() {
        if (startUtcEl) {
            var s = new Date(startEl.value);
            if (!isNaN(s.getTime())) startUtcEl.value = s.toISOString();
        }
        if (endUtcEl) {
            var e = new Date(endEl.value);
            if (!isNaN(e.getTime())) endUtcEl.value = e.toISOString();
        }
    }

    function sync() {
        if (!endsEditedByHand) {
            var start = new Date(startEl.value);
            var dur = parseInt(durEl.value, 10);
            if (!isNaN(start.getTime()) && !isNaN(dur) && dur >= 1) {
                endEl.value = toLocalValue(new Date(start.getTime() + dur * 60000));
            }
        }
        updateHiddenUtc();
    }

    startEl.addEventListener('change', sync);
    durEl.addEventListener('input', sync);
    endEl.addEventListener('input', function () {
        endsEditedByHand = true;
        updateHiddenUtc();
    });

    // Set the hidden fields once immediately, so even a Save click with no further
    // edits to the dates still carries a correct value, not an empty/stale one.
    updateHiddenUtc();
})();