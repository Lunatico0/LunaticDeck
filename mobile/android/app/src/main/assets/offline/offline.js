/*
 * Connection lost. Texts come from the native shell through window.LunaticDeckOffline, which also
 * retries the PC and opens the deck by itself. Set with textContent because the PC name comes from
 * the network.
 */
(function () {
  'use strict';

  var bridge = window.LunaticDeckOffline || null;
  var text = {};
  if (bridge) {
    try {
      text = JSON.parse(bridge.strings()) || {};
    } catch (e) {
      text = {};
    }
  }

  function t(key) {
    return typeof text[key] === 'string' ? text[key] : '';
  }

  document.documentElement.lang = t('lang') || 'en';
  Array.prototype.forEach.call(document.querySelectorAll('[data-text]'), function (element) {
    element.textContent = t(element.getAttribute('data-text'));
  });

  document.getElementById('switch-pc').addEventListener('click', function () {
    if (bridge) bridge.switchHost();
  });
})();
