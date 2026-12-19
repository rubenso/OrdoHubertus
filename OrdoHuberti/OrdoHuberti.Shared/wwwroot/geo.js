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

// Zvolený interval obnovení (sekundy); sdílí ho přepínač sdílení polohy i mapa.
export function getRefreshSeconds() {
    const n = parseInt(localStorage.getItem('ordo.refreshSeconds') || '', 10);
    return [5, 10, 30, 60].includes(n) ? n : 10;
}
