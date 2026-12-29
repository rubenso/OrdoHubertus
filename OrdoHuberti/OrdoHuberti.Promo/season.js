// Pozadí úvodu podle ročního období: jaro III–V, léto VI–VIII, podzim IX–X, listopad, zima XII–II
(function () {
  var m = new Date().getMonth() + 1;
  var s = m >= 3 && m <= 5 ? 'jaro'
        : m >= 6 && m <= 8 ? 'leto'
        : m === 11 ? 'listopad'
        : m >= 9 && m <= 10 ? 'podzim'
        : 'zima';
  document.documentElement.setAttribute('data-season', s);
})();
