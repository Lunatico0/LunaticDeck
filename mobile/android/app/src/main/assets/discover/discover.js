/*
 * Find PCs. Texts and the list come from the native shell through window.LunaticDeckDiscovery; the
 * shell pushes the list with window.LunaticDiscover.render(pcs). Rows are built with the DOM API, never
 * innerHTML, because PC names come from the network.
 */
(function () {
  'use strict';

  var SVG = 'http://www.w3.org/2000/svg';
  var bridge = window.LunaticDeckDiscovery || null;
  var text = readStrings();

  var found = document.getElementById('found');
  var rows = document.getElementById('rows');
  var listPanel = document.getElementById('list-panel');
  var manualPanel = document.getElementById('manual-panel');
  var address = document.getElementById('address');
  var port = document.getElementById('port');
  var error = document.getElementById('manual-error');

  function readStrings() {
    if (!bridge) return {};
    try {
      return JSON.parse(bridge.strings()) || {};
    } catch (e) {
      return {};
    }
  }

  function t(key) {
    return typeof text[key] === 'string' ? text[key] : '';
  }

  function countLabel(count) {
    if (count === 0) return t('foundNone');
    if (count === 1) return t('foundOne');
    return t('foundOther').replace('%1$d', String(count));
  }

  function icon(paths, extraClass) {
    var svg = document.createElementNS(SVG, 'svg');
    svg.setAttribute('class', extraClass ? 'icon ' + extraClass : 'icon');
    svg.setAttribute('width', '24');
    svg.setAttribute('height', '24');
    svg.setAttribute('viewBox', '0 0 24 24');
    svg.setAttribute('aria-hidden', 'true');
    var path = document.createElementNS(SVG, 'path');
    path.setAttribute('d', paths);
    svg.appendChild(path);
    return svg;
  }

  function row(pc) {
    var button = document.createElement('button');
    button.type = 'button';
    button.className = 'row';
    button.appendChild(icon('M3 5h18v11H3zM8 20h8M12 16v4'));

    var body = document.createElement('div');
    body.className = 'row-text';
    var name = document.createElement('div');
    name.className = 'row-name';
    name.textContent = pc.name;
    var host = document.createElement('div');
    host.className = 'row-host';
    host.textContent = String(pc.port) === t('defaultPort') ? pc.host : pc.host + ':' + pc.port;
    body.appendChild(name);
    body.appendChild(host);
    button.appendChild(body);

    var badge = document.createElement('span');
    badge.className = pc.paired ? 'row-badge row-badge-paired' : 'row-badge';
    badge.textContent = pc.paired ? t('badgePaired') : t('badgeNew');
    button.appendChild(badge);

    button.appendChild(icon('M9 6l6 6-6 6', 'icon-muted'));
    button.addEventListener('click', function () {
      if (bridge) bridge.choose(pc.key);
    });
    return button;
  }

  function render(pcs) {
    var list = Array.isArray(pcs) ? pcs : [];
    found.textContent = countLabel(list.length);
    rows.replaceChildren();
    list.forEach(function (pc) {
      rows.appendChild(row(pc));
    });
  }

  function showError(message) {
    error.textContent = message;
    var invalid = message ? 'true' : 'false';
    address.setAttribute('aria-invalid', invalid);
    port.setAttribute('aria-invalid', invalid);
  }

  function showManual(open) {
    listPanel.hidden = open;
    manualPanel.hidden = !open;
    if (open) {
      showError('');
      address.focus();
    }
  }

  document.documentElement.lang = t('lang') || 'en';
  Array.prototype.forEach.call(document.querySelectorAll('[data-text]'), function (element) {
    element.textContent = t(element.getAttribute('data-text'));
  });
  port.value = t('defaultPort');

  document.getElementById('add-by-ip').addEventListener('click', function () {
    showManual(true);
  });
  document.getElementById('manual-back').addEventListener('click', function () {
    showManual(false);
  });
  manualPanel.addEventListener('submit', function (event) {
    event.preventDefault();
    if (!bridge) return;
    showError(bridge.addManual(address.value, port.value) || '');
  });

  window.LunaticDiscover = { render: render };
  render([]);
  if (bridge) bridge.ready();
})();
