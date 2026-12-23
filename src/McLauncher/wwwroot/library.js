window.libraryDialog = {
    showCreateInstanceDialog(dialogId) {
        const dialog = document.getElementById(dialogId);
        if (dialog instanceof HTMLDialogElement && !dialog.open) {
            dialog.showModal();
        }
    },
    closeCreateInstanceDialog(dialogId) {
        const dialog = document.getElementById(dialogId);
        if (dialog instanceof HTMLDialogElement && dialog.open) {
            dialog.close();
        }
    }
};