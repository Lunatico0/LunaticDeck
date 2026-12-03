/*
 * Settings. Texts and state come from the native shell through window.LunaticDeckSettings; every
 * change goes back through it and the shell answers with window.LunaticSettings.render(state). Texts
 * are set with textContent, never innerHTML, because the PC name comes from the network.
 */
(function () {
  'use strict';

  var bridge = window.LunaticDeckSettings || null;
  var text = readJson(bridge && bridge.strings ? function () { return bridge.strings(); } : null);
  var state = {};
  var dragging = false;

  var vibration = document.getElementById('vibration');
  var screensaver = document.getElementById('screensaver');
  var brightness = document.getElementById('brightness');
  var brightnessValue = document.getElementById('brightness-value');
  var dim = document.getElementById('dim');
  var language = document.getElementById('language');
  var pcLine = document.getElementById('pc-line');
  var switchPc = document.getElementById('switch-pc');
  var version = document.getElementById('version');
  var updateText = document.getElementById('update-text');
  var updateDot = document.getElementById('update-dot');
  var update = document.getElementById('update');

  function readJson(read) {
    if (!read) return {};
    try {
      return JSON.parse(read()) || {};
    } catch (e) {
      return {};
    }
  }

  function t(key) {
    return typeof text[key] === 'string' ? text[key] : '';
  }

  function setSwitch(element, on) {
    element.setAttribute('aria-checked', on ? 'true' : 'false');
  }

  function setChoice(group, value) {
    Array.prototype.forEach.call(group.querySelectorAll('.segment'), function (segment) {
      segment.setAttribute('aria-checked', segment.getAttribute('data-value') === String(value) ? 'true' : 'false');
    });
  }

  function showBrightness(value) {
    brightness.value = String(value);
    brightness.style.setProperty('--fill', percentOfRange(value) + '%');
    brightnessValue.textContent = value + '%';
  }

  function percentOfRange(value) {
    var min = Number(brightness.min);
    var max = Number(brightness.max);
    if (!(max > min)) return 100;
    return ((value - min) / (max - min)) * 100;
  }

  function render(next) {
    state = next && typeof next === 'object' ? next : {};
    setSwitch(vibration, state.vibration === true);
    setSwitch(screensaver, state.screensaver === true);
    brightness.min = String(state.minBrightness);
    brightness.max = String(state.maxBrightness);
    if (!dragging) showBrightness(Number(state.brightness));
    setChoice(dim, state.dimAfter);
    setChoice(language, state.language);
    pcLine.textContent = state.pcLine || '';
    switchPc.hidden = state.hasPc !== true;
    version.textContent = state.version || '';
    updateText.textContent = state.updateText || '';
    updateText.hidden = !state.updateText;
    updateDot.hidden = state.updateAvailable !== true;
    update.textContent = state.updateButtonText || '';
    update.hidden = state.updateButton === 'none' && !state.updateButtonText;
    update.disabled = state.updateButton === 'none';
  }

  document.documentElement.lang = t('lang') || 'en';
  Array.prototype.forEach.call(document.querySelectorAll('[data-text]'), function (element) {
    element.textContent = t(element.getAttribute('data-text'));
  });
  Array.prototype.forEach.call(document.querySelectorAll('[data-label]'), function (element) {
    element.setAttribute('aria-label', t(element.getAttribute('data-label')));
  });

  window.LunaticSettings = { render: render };
  render(readJson(bridge && bridge.state ? function () { return bridge.state(); } : null));
  if (!bridge) return;

  document.getElementById('back').addEventListener('click', function () {
    bridge.back();
  });
  vibration.addEventListener('click', function () {
    bridge.setVibration(state.vibration !== true);
  });
  screensaver.addEventListener('click', function () {
    bridge.setScreensaver(state.screensaver !== true);
  });
  brightness.addEventListener('input', function () {
    dragging = true;
    var value = Number(brightness.value);
    showBrightness(value);
    bridge.previewBrightness(value);
  });
  brightness.addEventListener('change', function () {
    dragging = false;
    bridge.setBrightness(Number(brightness.value));
  });
  dim.addEventListener('click', function (event) {
    var segment = event.target.closest('.segment');
    if (segment) bridge.setDimAfter(Number(segment.getAttribute('data-value')));
  });
  language.addEventListener('click', function (event) {
    var segment = event.target.closest('.segment');
    if (segment) bridge.setLanguage(segment.getAttribute('data-value'));
  });
  switchPc.addEventListener('click', function () {
    bridge.switchHost();
  });
  update.addEventListener('click', function () {
    if (state.updateButton === 'install') {
      bridge.installUpdate();
    } else if (state.updateButton === 'check') {
      bridge.checkUpdates();
    }
  });
})();
