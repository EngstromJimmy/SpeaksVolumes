// Page helpers for Reader: drop a file anywhere on the page, and keep the word being read in view.

/**
 * Makes the whole page a drop target. A dropped file is handed to the file input, which raises
 * the normal InputFile change event in Blazor. The drop zone gets the class "dragging" while a
 * file is dragged over the page.
 */
export function initDropZone(fileInput, dropZone) {
    let depth = 0;
    const hasFiles = event => [...(event.dataTransfer?.types ?? [])].includes('Files');
    const setDragging = on => dropZone.classList.toggle('dragging', on);

    const onDragEnter = event => {
        if (!hasFiles(event)) return;
        event.preventDefault();
        depth++;
        setDragging(true);
    };
    const onDragOver = event => {
        if (!hasFiles(event)) return;
        event.preventDefault();
        event.dataTransfer.dropEffect = 'copy';
    };
    const onDragLeave = event => {
        if (!hasFiles(event)) return;
        depth = Math.max(0, depth - 1);
        if (depth === 0) setDragging(false);
    };
    const onDrop = event => {
        if (!hasFiles(event)) return;
        event.preventDefault();
        depth = 0;
        setDragging(false);
        // Prefer a file Reader can open; any other file still goes through, so Blazor shows the message.
        const file = [...event.dataTransfer.files].find(f => /\.(pdf|docx|txt|md|markdown)$/i.test(f.name))
            ?? event.dataTransfer.files[0];
        if (!file) return;
        const transfer = new DataTransfer();
        transfer.items.add(file);
        fileInput.files = transfer.files;
        fileInput.dispatchEvent(new Event('change', { bubbles: true }));
    };

    document.addEventListener('dragenter', onDragEnter);
    document.addEventListener('dragover', onDragOver);
    document.addEventListener('dragleave', onDragLeave);
    document.addEventListener('drop', onDrop);

    return {
        dispose() {
            document.removeEventListener('dragenter', onDragEnter);
            document.removeEventListener('dragover', onDragOver);
            document.removeEventListener('dragleave', onDragLeave);
            document.removeEventListener('drop', onDrop);
        },
    };
}

// Follow mode: scroll the current word (or sentence) into view when it leaves the viewport.
// If the user scrolls by hand, leave them alone until the next sentence starts.
let followedSentence = -1;
let userScrolledDuringSentence = false;
let listening = false;

function onUserScroll() {
    userScrolledDuringSentence = true;
}

function onScrollKey(event) {
    if (['PageUp', 'PageDown', 'Home', 'End', 'ArrowUp', 'ArrowDown', ' '].includes(event.key)) {
        userScrolledDuringSentence = true;
    }
}

export function follow(sentenceIndex) {
    if (!listening) {
        window.addEventListener('wheel', onUserScroll, { passive: true });
        window.addEventListener('touchmove', onUserScroll, { passive: true });
        window.addEventListener('keydown', onScrollKey);
        listening = true;
    }

    if (sentenceIndex !== followedSentence) {
        followedSentence = sentenceIndex;
        userScrolledDuringSentence = false;
    }

    if (sentenceIndex < 0 || userScrolledDuringSentence) {
        return;
    }

    const target = document.querySelector('.current-word') ?? document.querySelector('.current-sentence');
    if (!target) {
        return;
    }

    const rect = target.getBoundingClientRect();
    const top = document.querySelector('.controls')?.getBoundingClientRect().bottom ?? 0;
    const margin = 24;
    if (rect.top < top + margin || rect.bottom > window.innerHeight - margin) {
        const reduceMotion = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
        target.scrollIntoView({ block: 'center', behavior: reduceMotion ? 'auto' : 'smooth' });
    }
}
