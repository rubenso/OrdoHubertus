// Našeptávač honitby na stránce /demo: doplňuje seznam z /api/demo/honitby.
(function () {
    function init() {
        var input = document.getElementById('honitba');
        var list = document.getElementById('honitby-list');
        if (!input || !list || input.dataset.demoBound) return;
        input.dataset.demoBound = '1';
        var timer = null;
        input.addEventListener('input', function () {
            clearTimeout(timer);
            var q = input.value.trim();
            if (q.length < 2) return;
            timer = setTimeout(function () {
                fetch('/api/demo/honitby?q=' + encodeURIComponent(q))
                    .then(function (r) { return r.ok ? r.json() : []; })
                    .then(function (items) {
                        list.innerHTML = '';
                        items.forEach(function (label) {
                            var o = document.createElement('option');
                            o.value = label;
                            list.appendChild(o);
                        });
                    })
                    .catch(function () { });
            }, 200);
        });
    }
    init();
    document.addEventListener('DOMContentLoaded', init);
})();
