(function () {
    var attemptId = document.getElementById('attempt-id').value;
    var status = document.getElementById('attempt-status').value;
    var deadlineAt = new Date(document.getElementById('deadline-at').value);

    var timerValue = document.getElementById('timer-value');
    var saveStatus = document.getElementById('save-status');
    var submitBtn = document.getElementById('submit-btn');

    function getToken() {
        var el = document.querySelector('input[name="__RequestVerificationToken"]');
        return el ? el.value : null;
    }

    // The exam form has no antiforgery token of its own (it isn't a normal POST form),
    // so one hidden copy is borrowed from the navbar's logout form, which is always present.
    function tokenFieldExists() {
        return getToken() !== null;
    }

    function formatTime(totalSeconds) {
        if (totalSeconds < 0) totalSeconds = 0;
        var m = Math.floor(totalSeconds / 60);
        var s = totalSeconds % 60;
        return m + ':' + (s < 10 ? '0' : '') + s;
    }

    function renderTimer() {
        var secondsLeft = Math.round((deadlineAt.getTime() - Date.now()) / 1000);
        timerValue.textContent = formatTime(secondsLeft);
        timerValue.classList.toggle('timer-low', secondsLeft <= 60 && secondsLeft > 0);

        if (secondsLeft <= 0) {
            clearInterval(tickHandle);
            autoSubmit();
        }
    }

    var tickHandle = null;
    var autoSubmitted = false;

    function autoSubmit() {
        if (autoSubmitted) return;
        autoSubmitted = true;
        timerValue.textContent = '0:00';
        submitExam('Time is up. Submitting your exam...');
    }

    async function saveAnswer(questionId, body) {
        if (!tokenFieldExists()) return;

        saveStatus.textContent = 'Saving...';
        saveStatus.className = 'save-status';

        try {
            var response = await fetch('/Attempts/Save', {
                method: 'POST',
                headers: {
                    'RequestVerificationToken': getToken(),
                    'Content-Type': 'application/x-www-form-urlencoded'
                },
                body: 'attemptId=' + encodeURIComponent(attemptId) + '&' + body
            });

            if (response.status === 200) {
                saveStatus.textContent = 'Saved';
                saveStatus.className = 'save-status save-ok';
            } else if (response.status === 409) {
                // The attempt ended between page load and this save. Stop the clock,
                // disable further input, and let the student know why nothing more will save.
                var data = await response.json();
                saveStatus.textContent = data.message || 'This attempt has ended.';
                saveStatus.className = 'save-status save-err';
                clearInterval(tickHandle);
                disableAllInputs();
            } else {
                saveStatus.textContent = 'Could not save that answer. Check your connection.';
                saveStatus.className = 'save-status save-err';
            }
        } catch (err) {
            saveStatus.textContent = 'Could not save that answer. Check your connection.';
            saveStatus.className = 'save-status save-err';
        }
    }

    function disableAllInputs() {
        document.querySelectorAll('.answer-input').forEach(function (el) {
            el.disabled = true;
        });
        if (submitBtn) submitBtn.disabled = true;
    }

    async function submitExam(message) {
        disableAllInputs();
        if (message) {
            saveStatus.textContent = message;
            saveStatus.className = 'save-status';
        }

        if (!tokenFieldExists()) {
            window.location.reload();
            return;
        }

        try {
            await fetch('/Attempts/Submit', {
                method: 'POST',
                headers: {
                    'RequestVerificationToken': getToken(),
                    'Content-Type': 'application/x-www-form-urlencoded'
                },
                body: 'attemptId=' + encodeURIComponent(attemptId)
            });
        } catch (err) {
            // Even if this request fails, the deadline itself still protects the exam:
            // any later request that touches this attempt will find it overdue and close it.
        }

        window.location.reload();
    }

    function wireOptionInputs() {
        document.querySelectorAll('input[type="radio"][data-answer-type="option"]').forEach(function (input) {
            input.addEventListener('change', function () {
                var questionId = input.getAttribute('data-question-id');
                saveAnswer(questionId, 'questionId=' + encodeURIComponent(questionId) + '&selectedOptionId=' + encodeURIComponent(input.value));
            });
        });
    }

    function wireTextInputs() {
        document.querySelectorAll('textarea[data-answer-type="text"]').forEach(function (textarea) {
            var debounceHandle = null;
            textarea.addEventListener('input', function () {
                clearTimeout(debounceHandle);
                debounceHandle = setTimeout(function () {
                    var questionId = textarea.getAttribute('data-question-id');
                    saveAnswer(questionId, 'questionId=' + encodeURIComponent(questionId) + '&textAnswer=' + encodeURIComponent(textarea.value));
                }, 1200); // wait for a pause in typing, rather than saving on every keystroke
            });
        });
    }

    function wireSubmitButton() {
        if (!submitBtn) return;
        submitBtn.addEventListener('click', function () {
            if (confirm('Submit your exam now? You will not be able to change any answers after this.')) {
                submitExam('Submitting your exam...');
            }
        });
    }

    if (status === 'InProgress') {
        renderTimer();
        tickHandle = setInterval(renderTimer, 1000);
        wireOptionInputs();
        wireTextInputs();
        wireSubmitButton();
    } else if (timerValue) {
        timerValue.textContent = 'Ended';
    }
})();