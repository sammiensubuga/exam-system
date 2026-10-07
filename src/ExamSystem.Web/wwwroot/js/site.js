// Please see documentation at https://learn.microsoft.com/aspnet/core/client-side/bundling-and-minification
// for details on configuring this project to bundle and minify static web assets.

// Write your JavaScript code.

// Reusable in-app confirmation, replacing the browser's native confirm() dialog
// (which shows as an ugly "This page says..." box the person can't style or trust
// is actually part of the app). Returns a Promise<boolean>, same calling shape as
// confirm() so call sites just add "await" and "async".
function appConfirm(message) {
    return new Promise(function (resolve) {
        var modalEl = document.getElementById('appConfirmModal');
        var modal = bootstrap.Modal.getOrCreateInstance(modalEl);
        document.getElementById('appConfirmMessage').textContent = message;

        var okBtn = document.getElementById('appConfirmOk');
        var cancelBtn = document.getElementById('appConfirmCancel');

        function cleanup(result) {
            okBtn.removeEventListener('click', onOk);
            cancelBtn.removeEventListener('click', onCancel);
            modalEl.removeEventListener('hidden.bs.modal', onDismiss);
            modal.hide();
            resolve(result);
        }
        function onOk() { cleanup(true); }
        function onCancel() { cleanup(false); }
        function onDismiss() { resolve(false); }

        okBtn.addEventListener('click', onOk);
        cancelBtn.addEventListener('click', onCancel);
        modalEl.addEventListener('hidden.bs.modal', onDismiss, { once: true });

        modal.show();
    });
}

// Any form with class "confirm-submit" and a data-confirm-message attribute
// shows the in-app modal before actually submitting, instead of a native confirm().
document.addEventListener('DOMContentLoaded', function () {
    document.querySelectorAll('form.confirm-submit').forEach(function (form) {
        form.addEventListener('submit', function (e) {
            if (form.dataset.confirmed === 'true') {
                return; // already confirmed, let it through
            }
            e.preventDefault();
            var message = form.dataset.confirmMessage || 'Are you sure?';
            appConfirm(message).then(function (ok) {
                if (ok) {
                    form.dataset.confirmed = 'true';
                    form.submit();
                }
            });
        });
    });
});