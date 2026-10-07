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

            wireSpeechToText(textarea);
        });
    }

    // Adds a dictation button next to a short-answer textarea, using the browser's
    // built-in Speech Recognition API. Only Chrome and Edge support this reliably
    // (Firefox and Safari don't, or only partially) — so on an unsupported browser
    // this quietly does nothing rather than showing a button that would just fail.
    function wireSpeechToText(textarea) {
        var SpeechRecognitionCtor = window.SpeechRecognition || window.webkitSpeechRecognition;
        if (!SpeechRecognitionCtor) return;

        var micBtn = document.createElement('button');
        micBtn.type = 'button';
        micBtn.className = 'mic-btn';
        micBtn.setAttribute('aria-label', 'Answer by voice');
        micBtn.innerHTML = '&#127908;'; // microphone emoji, no external icon dependency
        textarea.insertAdjacentElement('afterend', micBtn);

        var recognition = new SpeechRecognitionCtor();
        recognition.continuous = true;
        recognition.interimResults = false;
        recognition.lang = 'en-US';

        var listening = false;

        recognition.onresult = function (event) {
            var transcript = '';
            for (var i = event.resultIndex; i < event.results.length; i++) {
                transcript += event.results[i][0].transcript;
            }
            if (!transcript) return;

            var needsSpace = textarea.value.length > 0 && !/\s$/.test(textarea.value);
            textarea.value += (needsSpace ? ' ' : '') + transcript.trim();

            // Fires the same 'input' listener that drives autosave, so a dictated
            // answer gets saved exactly like a typed one.
            textarea.dispatchEvent(new Event('input', { bubbles: true }));
        };

        recognition.onerror = function () {
            listening = false;
            micBtn.classList.remove('mic-btn-active');
        };

        recognition.onend = function () {
            listening = false;
            micBtn.classList.remove('mic-btn-active');
        };

        micBtn.addEventListener('click', function () {
            if (listening) {
                recognition.stop();
                return;
            }
            try {
                recognition.start();
                listening = true;
                micBtn.classList.add('mic-btn-active');
            } catch (err) {
                // Already running, or mic permission denied — either way, nothing to recover here.
            }
        });
    }

    function wireSubmitButton() {
        if (!submitBtn) return;
        submitBtn.addEventListener('click', async function () {
            var ok = await appConfirm('Submit your exam now? You will not be able to change any answers after this.');
            if (ok) {
                submitExam('Submitting your exam...');
            }
        });
    }

    function captureSnapshotBlob() {
        return new Promise(function (resolve) {
            if (!proctorVideo || !proctorVideo.videoWidth) {
                resolve(null);
                return;
            }
            var canvas = document.createElement('canvas');
            canvas.width = proctorVideo.videoWidth;
            canvas.height = proctorVideo.videoHeight;
            canvas.getContext('2d').drawImage(proctorVideo, 0, 0);
            canvas.toBlob(function (blob) { resolve(blob); }, 'image/jpeg', 0.8);
        });
    }

    async function reportProctorEvent(type) {
        if (!tokenFieldExists()) return;

        try {
            var body = new FormData();
            body.append('attemptId', attemptId);
            body.append('type', type);

            var snapshotBlob = await captureSnapshotBlob();
            if (snapshotBlob) {
                body.append('snapshot', snapshotBlob, 'snapshot.jpg');
            }

            var response = await fetch('/Attempts/ProctorEvent', {
                method: 'POST',
                headers: {
                    'RequestVerificationToken': getToken()
                    // No Content-Type header here: the browser sets the correct
                    // multipart boundary itself for FormData. Setting it by hand breaks it.
                },
                body: body
            });

            var data = await response.json();

            if (data.terminated) {
                clearInterval(tickHandle);
                disableAllInputs();
                saveStatus.textContent = 'This attempt was ended automatically by the proctoring system.';
                saveStatus.className = 'save-status save-err';
                if (typeof stopProctoring === 'function') stopProctoring();
                setTimeout(function () { window.location.reload(); }, 2000);
            }
        } catch (err) {
            // A dropped report is not treated as a crisis: the next successful check,
            // or the deadline itself, still protects the attempt either way.
        }
    }

    // Sends a plain "what do you look like right now" frame for the teacher's live
    // monitoring grid. Entirely separate from reportProctorEvent above: no event type,
    // no severity scoring, no DB row — the server just overwrites one blob per attempt.
    // A failed send here is never shown to the student; it only means the teacher's
    // grid tile goes stale until the next successful one.
    async function sendLiveSnapshot() {
        if (!tokenFieldExists()) return;

        var snapshotBlob = await captureSnapshotBlob();
        if (!snapshotBlob) return;

        try {
            var body = new FormData();
            body.append('attemptId', attemptId);
            body.append('snapshot', snapshotBlob, 'live.jpg');

            await fetch('/Attempts/LiveSnapshot', {
                method: 'POST',
                headers: {
                    'RequestVerificationToken': getToken()
                },
                body: body
            });
        } catch (err) {
            // Silently skipped — see comment above.
        }
    }

    var proctorVideo = document.getElementById('proctor-video');
    var proctorStatusEl = document.getElementById('proctor-status');
    var proctorTickHandle = null;
    var liveSnapshotTickHandle = null;
    var proctorMonitor = null;

    async function startProctoring() {
        if (!proctorVideo) return; // this page's exam is not proctored

        try {
            var stream = await navigator.mediaDevices.getUserMedia({ video: true });
            proctorVideo.srcObject = stream;
        } catch (err) {
            proctorStatusEl.textContent = 'Camera access was denied. Proctoring cannot run without it.';
            reportProctorEvent('MissedHeartbeat');
            return;
        }

        await faceapi.nets.tinyFaceDetector.loadFromUri('/js/models');

        proctorMonitor = createProctorMonitor();
        proctorStatusEl.textContent = 'Monitoring active';
        proctorTickHandle = setInterval(async function () {
            var options = new faceapi.TinyFaceDetectorOptions();
            var detections = await faceapi.detectAllFaces(proctorVideo, options);

            var flagged = proctorMonitor.recordCheck(detections.length);
            if (flagged) {
                reportProctorEvent(flagged);
                proctorStatusEl.textContent = flagged === 'NoFace'
                    ? 'No face detected — recorded'
                    : 'Multiple faces detected — recorded';
            } else {
                proctorStatusEl.textContent = detections.length === 1 ? 'Monitoring active' : 'Checking...';
            }
        }, 1500); // matches the spike's polling interval: check every 1.5s, not every frame

        // Separate, slower cadence for the teacher's live view — this has nothing to do
        // with flagging, so it doesn't need to run anywhere near as often as the face check.
        sendLiveSnapshot();
        liveSnapshotTickHandle = setInterval(sendLiveSnapshot, 5000);
    }

    function stopProctoring() {
        if (proctorTickHandle) clearInterval(proctorTickHandle);
        if (liveSnapshotTickHandle) clearInterval(liveSnapshotTickHandle);
        if (proctorVideo && proctorVideo.srcObject) {
            proctorVideo.srcObject.getTracks().forEach(function (track) { track.stop(); });
        }
    }

    document.addEventListener('visibilitychange', function () {
        if (document.hidden && status === 'InProgress' && proctorMonitor) {
            reportProctorEvent('TabSwitch');
        }
    });

    document.addEventListener('copy', blockClipboardEvent);
    document.addEventListener('cut', blockClipboardEvent);
    document.addEventListener('paste', blockClipboardEvent);

    function blockClipboardEvent(e) {
        if (status !== 'InProgress') return;
        e.preventDefault();
        if (proctorMonitor) {
            reportProctorEvent('CopyPaste');
        }
        saveStatus.textContent = 'Copy and paste are disabled during this exam.';
        saveStatus.className = 'save-status save-err';
        setTimeout(function () {
            if (saveStatus.textContent === 'Copy and paste are disabled during this exam.') {
                saveStatus.textContent = '';
                saveStatus.className = 'save-status';
            }
        }, 2500);
    }

        // ---- Chat with teacher ----
    var chatToggle = document.getElementById('chat-toggle');
    var chatPanel = document.getElementById('chat-panel');
    var chatClose = document.getElementById('chat-close');
    var chatMessages = document.getElementById('chat-messages');
    var chatForm = document.getElementById('chat-form');
    var chatInput = document.getElementById('chat-input');
    var chatUnreadBadge = document.getElementById('chat-unread-badge');
    var chatLastId = 0;
    var chatUnseenWhileClosed = 0;
    var chatPollHandle = null;

    function renderChatMessage(m) {
        var row = document.createElement('div');
        row.className = 'chat-message ' + (m.fromTeacher ? 'chat-message-teacher' : 'chat-message-student');
        row.textContent = m.text;
        chatMessages.appendChild(row);
    }

    async function pollChat() {
        try {
            var res = await fetch('/Attempts/Messages?attemptId=' + encodeURIComponent(attemptId) + '&afterId=' + chatLastId);
            if (!res.ok) return;
            var data = await res.json();
            if (data.length === 0) return;

            data.forEach(function (m) {
                renderChatMessage(m);
                chatLastId = m.id;
                if (m.fromTeacher && chatPanel.style.display === 'none') {
                    chatUnseenWhileClosed++;
                }
            });
            chatMessages.scrollTop = chatMessages.scrollHeight;

            if (chatUnseenWhileClosed > 0) {
                chatUnreadBadge.textContent = chatUnseenWhileClosed;
                chatUnreadBadge.style.display = 'inline-block';
            }
        } catch (err) {
            // A missed poll just means the next one picks it up.
        }
    }

    if (chatToggle) {
        chatToggle.addEventListener('click', function () {
            var isOpen = chatPanel.style.display !== 'none';
            chatPanel.style.display = isOpen ? 'none' : 'flex';
            if (!isOpen) {
                chatUnseenWhileClosed = 0;
                chatUnreadBadge.style.display = 'none';
                chatMessages.scrollTop = chatMessages.scrollHeight;
            }
        });

        chatClose.addEventListener('click', function () {
            chatPanel.style.display = 'none';
        });

        chatForm.addEventListener('submit', async function (e) {
            e.preventDefault();
            var text = chatInput.value.trim();
            if (!text || !tokenFieldExists()) return;

            chatInput.value = '';
            try {
                await fetch('/Attempts/SendMessage', {
                    method: 'POST',
                    headers: {
                        'RequestVerificationToken': getToken(),
                        'Content-Type': 'application/x-www-form-urlencoded'
                    },
                    body: 'attemptId=' + encodeURIComponent(attemptId) + '&text=' + encodeURIComponent(text)
                });
                pollChat();
            } catch (err) {
                // The next poll will still pick up anything that actually landed.
            }
        });

        pollChat();
        chatPollHandle = setInterval(pollChat, 4000);
    }

    if (status === 'InProgress') {
        renderTimer();
        tickHandle = setInterval(renderTimer, 1000);
        wireOptionInputs();
        wireTextInputs();
        wireSubmitButton();

        if (proctorVideo) {
            // Fullscreen was tried and dropped: it kept fighting page reloads in testing.
            // Camera monitoring starts directly, on page load, same as it did before fullscreen
            // was ever added.
            startProctoring();
       
        }
    } else if (timerValue) {
        timerValue.textContent = 'Ended';
    }
})();