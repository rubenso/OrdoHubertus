const maps = new Map();
let nextId = 0;

export function create(elementId, latitude, longitude, zoom, boundary, callback) {
    if (!window.L) throw new Error('Leaflet is unavailable');
    const map = L.map(elementId, { minZoom: 2, maxZoom: 19, worldCopyJump: true }).setView([latitude, longitude], zoom);
    const outline = L.layerGroup().addTo(map);
    const state = { map, outline, callback, drawing: false, points: [], tiles: null };
    const id = String(++nextId);
    maps.set(id, state);
    map.on('click', async event => {
        if (!state.drawing) return;
        const lon = L.Util.wrapNum(event.latlng.lng, [-180, 180], true);
        const lat = Math.max(-85.05112878, Math.min(85.05112878, event.latlng.lat));
        state.points.push([lon, lat]);
        outline.clearLayers();
        L.polyline(state.points.map(p => [p[1], p[0]]), { color: '#155d89' }).addTo(outline);
        for (const point of state.points) L.circleMarker([point[1], point[0]], { radius: 4, color: '#265a3e' }).addTo(outline);
        const ring = state.points.length ? [...state.points, state.points[0]] : [];
        await callback.invokeMethodAsync('BoundaryChanged', JSON.stringify({ type: 'Polygon', coordinates: [ring] }));
    });
    if (boundary) showBoundary(id, boundary);
    return id;
}

export function enableTiles(id) {
    const state = maps.get(id);
    if (!state.tiles) {
        state.tiles = L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
            maxZoom: 19,
            attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors'
        });
        let reported = false;
        state.tiles.on('tileerror', () => {
            if (!reported) {
                reported = true;
                state.callback.invokeMethodAsync('TilesFailed');
            }
        });
        state.tiles.addTo(state.map);
    }
}

export function startDrawing(id) {
    const state = maps.get(id);
    state.drawing = true;
    state.points = [];
    state.outline.clearLayers();
    return state.callback.invokeMethodAsync('BoundaryChanged', null);
}

export function clearBoundary(id) {
    const state = maps.get(id);
    state.drawing = false;
    state.points = [];
    state.outline.clearLayers();
    return state.callback.invokeMethodAsync('BoundaryChanged', null);
}

export function showBoundary(id, boundary) {
    const state = maps.get(id);
    state.drawing = false;
    state.points = [];
    state.outline.clearLayers();
    if (boundary) L.geoJSON(JSON.parse(boundary), { style: { color: '#155d89', fillColor: '#265a3e', fillOpacity: 0.18 } }).addTo(state.outline);
}

export function getView(id) {
    const state = maps.get(id);
    const center = state.map.getCenter();
    return { latitude: center.lat, longitude: L.Util.wrapNum(center.lng, [-180, 180], true), zoom: state.map.getZoom() };
}

export function dispose(id) {
    const state = maps.get(id);
    if (state) state.map.remove();
    maps.delete(id);
}
