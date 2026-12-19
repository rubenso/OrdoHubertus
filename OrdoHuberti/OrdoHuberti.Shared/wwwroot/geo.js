// Poloha zařízení pro formuláře. Vrací objekt místo výjimky, aby chyba nerozbila obvod Blazoru.
export function getPosition() {
    return new Promise(resolve => {
        if (!navigator.geolocation) {
            resolve({ error: "unsupported" });
            return;
        }
        navigator.geolocation.getCurrentPosition(
            p => resolve({ lat: p.coords.latitude, lon: p.coords.longitude, accuracy: p.coords.accuracy }),
            e => resolve({ error: e.code === 1 ? "denied" : "unavailable" }),
            { enableHighAccuracy: true, timeout: 15000, maximumAge: 0 });
    });
}

// Příznak „sdílím polohu“ si prohlížeč pamatuje, aby se sdílení po obnovení stránky obnovilo.
export function getFlag(key) {
    return localStorage.getItem(key) === '1';
}

export function setFlag(key, value) {
    if (value) localStorage.setItem(key, '1');
    else localStorage.removeItem(key);
}

// Platforma pro volbu návodu; iPadOS se hlásí jako Mac s dotykem.
export function getPlatform() {
    const ua = navigator.userAgent || '';
    if (/iPhone|iPad|iPod/i.test(ua) || (/Macintosh/i.test(ua) && navigator.maxTouchPoints > 1)) return 'ios';
    if (/Android/i.test(ua)) return 'android';
    return 'other';
}

// Stav oprávnění k poloze (granted/prompt/denied); Safari ho nemusí podporovat, pak "unknown".
export async function getPermissionState() {
    try {
        if (!navigator.permissions) return 'unknown';
        return (await navigator.permissions.query({ name: 'geolocation' })).state;
    } catch { return 'unknown'; }
}

// Po návratu na stránku (z nastavení systému) nebo po změně oprávnění zavolá .NET, aby polohu znovu načetl.
let watchHandlers = null;
export function watchReturn(dotNetRef) {
    unwatchReturn();
    const notify = () => dotNetRef.invokeMethodAsync('OnReturned').catch(() => { });
    const onVisible = () => { if (document.visibilityState === 'visible') notify(); };
    document.addEventListener('visibilitychange', onVisible);
    let status = null;
    if (navigator.permissions) {
        navigator.permissions.query({ name: 'geolocation' }).then(s => {
            status = s;
            s.addEventListener('change', notify);
            if (!watchHandlers) s.removeEventListener('change', notify);
        }).catch(() => { });
    }
    watchHandlers = { onVisible, notify, get status() { return status; } };
}

export function unwatchReturn() {
    if (!watchHandlers) return;
    document.removeEventListener('visibilitychange', watchHandlers.onVisible);
    watchHandlers.status?.removeEventListener('change', watchHandlers.notify);
    watchHandlers = null;
}

// Zvolený interval obnovení (sekundy); sdílí ho přepínač sdílení polohy i mapa.
export function getRefreshSeconds() {
    const n = parseInt(localStorage.getItem('ordo.refreshSeconds') || '', 10);
    return [5, 10, 30, 60].includes(n) ? n : 10;
}
