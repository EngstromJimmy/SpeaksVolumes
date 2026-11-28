// Plays one clip at a time in a single HTMLAudioElement for Reader. Blazm.Piper only synthesizes;
// this module gives what its PlayAsync lacks: pause/resume, playbackRate changes, the duration,
// an ended callback and the current time about 15 times per second while playing.
//
// Every load gets an id from .NET; callbacks carry it so .NET can ignore events of an older clip.

const timeUpdateIntervalMs = 66;

export function createPlayer(dotNetRef) {
    return new ReaderAudioPlayer(dotNetRef);
}

class ReaderAudioPlayer {
    constructor(dotNetRef) {
        this.dotNetRef = dotNetRef;
        this.audio = new Audio();
        this.audio.preload = 'auto';
        this.audio.preservesPitch = true;
        this.loadId = 0;
        this.timer = 0;
        this.rejectPendingLoad = null;

        this.audio.addEventListener('ended', () => {
            this.stopTimer();
            this.report();
            this.dotNetRef.invokeMethodAsync('OnEnded', this.loadId);
        });
    }

    /** Loads a clip at the given rate; resolves with its duration in seconds. */
    load(url, rate, loadId) {
        this.stopTimer();
        this.rejectPendingLoad?.(new Error('Superseded by a newer clip.'));
        this.loadId = loadId;
        const audio = this.audio;

        return new Promise((resolve, reject) => {
            const cleanup = () => {
                audio.removeEventListener('loadedmetadata', onLoaded);
                audio.removeEventListener('error', onError);
                this.rejectPendingLoad = null;
            };
            const onLoaded = () => { cleanup(); resolve(audio.duration); };
            const onError = () => { cleanup(); reject(new Error(audio.error?.message || 'The audio clip could not be loaded.')); };
            this.rejectPendingLoad = error => { cleanup(); reject(error); };

            audio.addEventListener('loadedmetadata', onLoaded);
            audio.addEventListener('error', onError);
            audio.src = url;
            // load() resets playbackRate to defaultPlaybackRate, so set both.
            this.setRate(rate);
            audio.load();
            this.setRate(rate);
        });
    }

    async play() {
        await this.audio.play();
        this.startTimer();
    }

    pause() {
        this.audio.pause();
        this.stopTimer();
        this.report();
    }

    resume() {
        return this.play();
    }

    stop() {
        this.rejectPendingLoad?.(new Error('Stopped.'));
        this.stopTimer();
        this.audio.pause();
        this.audio.removeAttribute('src');
        this.audio.load();
    }

    setRate(rate) {
        this.audio.defaultPlaybackRate = rate;
        this.audio.playbackRate = rate;
        this.audio.preservesPitch = true;
    }

    dispose() {
        this.stop();
        this.dotNetRef = null;
    }

    startTimer() {
        this.stopTimer();
        this.timer = setInterval(() => this.report(), timeUpdateIntervalMs);
    }

    stopTimer() {
        if (this.timer) {
            clearInterval(this.timer);
            this.timer = 0;
        }
    }

    report() {
        this.dotNetRef?.invokeMethodAsync('OnTimeUpdate', this.loadId, this.audio.currentTime);
    }
}
