import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { mkdir, readFile, writeFile } from 'node:fs/promises';
import { createServer } from 'node:net';
import { join } from 'node:path';
import { setTimeout as sleep } from 'node:timers/promises';

const [workbench, browser, temp] = process.argv.slice(2);
assert(workbench && browser && temp, 'Expected the workbench DLL, Chromium executable and test directory');
const home = join(temp, 'browser-fixture');
const dataDir = join(home, 'BepInEx', 'plugins', 'zh-cn', 'web-workbench');
await mkdir(dataDir, { recursive: true });
const revision = '1'.repeat(32);
await writeFile(join(dataDir, 'f12.snapshot.json'), JSON.stringify({
  schema: 1, domain: 'f12', revision, draftVersion: 2, capturedAt: new Date().toISOString(),
  rows: Array.from({ length: 73 }, (_, i) => ({
    id: 'row-' + i, group: 'fixture', name: 'Fixture', field: ['Description', 'DispName', 'Text'][i % 3],
    source: 'Option ' + i, context: 'Test'
  }))
}));
const portProbe = createServer();
await new Promise(resolve => portProbe.listen(0, '127.0.0.1', resolve));
const port = portProbe.address().port;
await new Promise(resolve => portProbe.close(resolve));
const site = `http://127.0.0.1:${port}`;
const app = spawn('dotnet', [workbench, home, String(port)], { stdio: 'ignore', windowsHide: true });
const browserProfile = join(home, 'chrome-profile');
let chrome, connection;
try {
  let listening = false;
  for (let tries = 0; tries < 50; ++tries) {
    try { listening = (await fetch(site)).ok; } catch { }
    if (listening) break;
    await sleep(100);
  }
  assert(listening, 'web workbench started');
  chrome = spawn(browser, [
    '--headless=new', '--no-sandbox', '--disable-gpu', '--disable-background-networking', '--disable-component-update',
    '--no-first-run', '--window-size=1440,960', '--remote-debugging-port=0', `--user-data-dir=${browserProfile}`, site
  ], { stdio: 'ignore', windowsHide: true });
  let debugPort;
  for (let tries = 0; tries < 60; ++tries) {
    try { debugPort = (await readFile(join(browserProfile, 'DevToolsActivePort'), 'utf8')).split('\n')[0]; } catch { }
    if (debugPort) break;
    await sleep(100);
  }
  assert(debugPort, 'Chrome exposes DevTools');
  const targets = await (await fetch(`http://127.0.0.1:${debugPort}/json/list`)).json();
  connection = new WebSocket(targets.find(target => target.type === 'page').webSocketDebuggerUrl);
  await new Promise((resolve, reject) => { connection.addEventListener('open', resolve); connection.addEventListener('error', reject); });
  let id = 0;
  async function evaluate(expression) {
    const messageId = ++id;
    const result = await new Promise(resolve => {
      const onMessage = event => {
        const message = JSON.parse(event.data);
        if (message.id !== messageId) return;
        connection.removeEventListener('message', onMessage);
        resolve(message);
      };
      connection.addEventListener('message', onMessage);
      connection.send(JSON.stringify({ id: messageId, method: 'Runtime.evaluate', params: { expression, awaitPromise: true, returnByValue: true } }));
    });
    assert(!result.error && !result.result.exceptionDetails, JSON.stringify(result));
    return result.result.result.value;
  }
  for (let tries = 0; tries < 30 && !await evaluate("typeof confirmPaidApi === 'function'"); ++tries) await sleep(100);
  assert(await evaluate(`(() => {
    const menu = document.querySelector('#toolsMenu');
    const summary = menu.querySelector('summary');
    const closed = getComputedStyle(summary).backgroundColor;
    summary.click();
    const highlighted = menu.open && getComputedStyle(summary).backgroundColor !== closed;
    summary.click();
    return highlighted && !menu.open && getComputedStyle(summary).backgroundColor === closed;
  })()`));
  assert(await evaluate(`(async () => {
    const fetchFromHost = window.fetch;
    let fika = false;
    let probes = 0;
    const attempts = [];
    window.fetch = (path, ...options) => {
      if (path === '/api/direct/probe') {
        probes++;
        return Promise.resolve(new Response(JSON.stringify({ fika, needsKey: fika }), { status: 200 }));
      }
      if (path === '/api/direct/connect') {
        attempts.push(JSON.parse(options[0].body));
        return Promise.resolve(new Response(null, { status: 204 }));
      }
      return fetchFromHost.call(window, path, ...options);
    };
    try {
      document.querySelector('#directServer').click();
      const dialog = document.querySelector('#directServerDialog');
      const keyField = document.querySelector('#directKeyField');
      const key = document.querySelector('#directKey');
      const connect = document.querySelector('#directConnect');
      const local = dialog.open && key.type === 'password' && keyField.hidden && !connect.disabled
        && probes === 0
        && document.querySelector('#directAddress').value === 'https://127.0.0.1:6969';
      await changeDirectConnection(true);
      const autoConnected = probes === 1 && attempts.length === 1 && attempts[0].adminKey === '' && !dialog.open;
      await new Promise(resolve => setTimeout(resolve, 0));
      fika = true;
      document.querySelector('#directServer').click();
      await changeDirectConnection(true);
      const protectedServer = probes === 2 && attempts.length === 1 && !keyField.hidden && connect.disabled;
      key.value = 'fixture';
      key.dispatchEvent(new Event('input'));
      const ready = !connect.disabled;
      await changeDirectConnection(true);
      return local && autoConnected && protectedServer && ready && attempts[1]?.adminKey === 'fixture';
    } finally {
      document.querySelector('#directClose').click();
      window.fetch = fetchFromHost;
    }
  })()`));
  assert(await evaluate(`(async () => {
    const saved = window.fetch, savedConfirm = window.confirm;
    const sessionId = 'ab'.repeat(16);
    let checked = false;
    const reply = data => Promise.resolve(new Response(JSON.stringify(data)));
    window.fetch = (path, ...options) => {
      if (path === '/api/server-connection') return reply({ id:'test', direct:true, fika:true, reviewSession:sessionId, address:'https://localhost' });
      if (path === '/api/direct/pending') return reply({ entries:checked ? [] : [
        { submissionId:'cd'.repeat(16), source:'Test', translation:'测试', player:'test', id:'item', stale:false },
        { submissionId:'ef'.repeat(16), source:'Old', translation:'原稿', player:'test', id:'old', stale:true }
      ], page:1, pages:1, total:checked ? 0 : 2 });
      if (path === '/api/direct/decision') {
        const body = JSON.parse(options[0].body);
        checked = body.approve && body.translation === '已审核' && body.reviewSession === sessionId;
        return reply({ approved:true, submissionId:body.submissionId });
      }
      return saved.call(window, path, ...options);
    };
    try {
      await refreshServerConnection();
      $('pendingTab').click();
      for(let i=0;i<30 && pending.busy;i++) await new Promise(r=>setTimeout(r,15));
      if (!$('pendingDialog').open || $('pendingSource').textContent !== 'Test') return false;
      if ($('readyCards').querySelectorAll('button').length !== 1 || $('staleCards').querySelectorAll('button').length !== 1) return false;
      $('staleCards').querySelector('button').click();
      if (!$('pendingApprove').disabled || $('pendingReject').disabled) return false;
      $('pendingSelect').selectedIndex = 0; $('pendingSelect').onchange();
      $('pendingText').value = '已审核';
      window.confirm = () => false;
      await decideCandidate(true);
      if (checked) return false;
      window.confirm = () => true;
      await decideCandidate(true);
      return checked && $('decisionCount').textContent === '1' && $('pendingPanel').hidden && $('pendingStatus').textContent.includes('已批准');
    } finally {
      $('pendingDialog').close(); window.fetch = saved; window.confirm = savedConfirm;
      await refreshServerConnection();
    }
  })()`));
  assert.deepEqual(await evaluate(`(async () => {
    const saved = window.fetch, savedConfirm = window.confirm;
    let revision = '', checks = 0, writes = 0;
    const reply = data => Promise.resolve(new Response(JSON.stringify(data)));
    const row = { id:'entry', group:'fixture', name:'任务', source:'Name', context:'quest', stamp:'stamp' };
    const conn = { id:'test', direct:true, address:'https://localhost', indexSession:'ef'.repeat(16),
      sourceIndex:{ waiting:true, blocked:true, message:'正在建立来源索引（37/120）', retryAfterSeconds:1 } };
    window.fetch = (path, ...options) => {
      if (path === '/api/server-connection') return reply(conn);
      if (path === '/api/direct/refresh') {
        if (JSON.parse(options[0].body).indexSession === conn.indexSession) checks++;
        revision = 'c'.repeat(32);
        conn.sourceIndex = { waiting:false, blocked:false, message:'跳过 1 个文件，请检查服务端日志。' };
        return reply({});
      }
      if (path === '/api/server/status') return reply({revision});
      if (path.startsWith('/api/server/catalog?')) return reply(revision ?
        {available:true, revision, groups:[{id:'fixture', name:'任务', count:1}], total:1, rows:[row]} : {available:false});
      if (path === '/api/server/draft') return reply({});
      if (path === '/api/server/selection-resolve') return reply({rows:[row]});
      if (path.startsWith('/api/server/') || path === '/api/direct/publish') { writes++; return reply({}); }
      return saved.call(window, path, ...options);
    };
    try {
      await refreshServerConnection();
      switchView('server');
      for (let i = 0; i < 30 && $('total').textContent !== '等待目录'; ++i) await new Promise(resolve => setTimeout(resolve, 10));
      const building = !$('serverNotice').hidden && $('serverNotice').textContent.includes('37/120') &&
        !$('rows').textContent.includes('导出') && $('total').textContent === '等待目录' && $('directPublish').disabled;
      for (let i=0; i<80 && !state.revision; ++i) await new Promise(resolve => setTimeout(resolve, 30));
      const ready = state.rows[0]?.id === 'entry' && $('serverNotice').textContent.includes('跳过');
      patch(row, '已填译文');
      state.selected.set(keyOf(row), row);
      state.selected.set('gone', {id:'removed', group:'gone'});
      sourceScope = new Set(['fixture','gone']);
      revision = 'd'.repeat(32);
      await refreshInBackground();
      const preserved = !$('recheckServerDraft').hidden && $('manualSave').disabled && state.edits.get(keyOf(row))?.text === '已填译文';
      window.confirm = () => true;
      await $('recheckServerDraft').onclick();
      const reviewed = state.dirty && state.revision === revision && state.edits.size === 1 && !draftNeedsCheck &&
        state.selected.size === 1 && sourceScope.size === 1;
      return { building, ready, checks, preserved, reviewed, writes };
    } finally {
      window.fetch = saved;
      window.confirm = savedConfirm;
      state.dirty = false;
      switchView('f12');
      await refreshServerConnection();
      await load({restore:true});
    }
  })()`), { building:true, ready:true, checks:1, preserved:true, reviewed:true, writes:0 });
  const layout = await evaluate(`(() => {
    const stop = document.querySelector('#apiStop');
    const start = document.querySelector('#translate');
    const offlineStop = document.querySelector('#cfgApiStop');
    const title = document.querySelector('#editorTitle');
    const sidebar = document.querySelector('.controls').getBoundingClientRect();
    const bar = document.querySelector('.task-bar');
    return {
      buttonOrder: !stop.closest('header') && stop.nextElementSibling === start && offlineStop.nextElementSibling.id === 'cfgTranslate',
      manualMode: !document.querySelector('#manualGuide').hidden && document.querySelector('#providerControls').hidden
        && document.querySelector('#apiSelection').hidden && document.querySelector('#taskBar').hidden,
      proportionalWidth: window.innerWidth <= 900 || sidebar.width <= Math.max(331, window.innerWidth * .29),
      taskBarAboveEditor: Boolean(bar.compareDocumentPosition(title) & Node.DOCUMENT_POSITION_FOLLOWING)
        && getComputedStyle(bar).position === 'sticky',
      menu: document.querySelector('#toolsMenu > summary').textContent,
      modesInSidebar: title.closest('.controls') === document.querySelector('#manualMode').closest('.controls')
    };
  })()`);
  assert.deepEqual(layout, { buttonOrder: true, manualMode: true, proportionalWidth: true, taskBarAboveEditor: true, menu: '更多', modesInSidebar: true });
  assert(await evaluate(`(async () => {
    localStorage.setItem('volcano-paid-api-notice-v1', 'skip');
    if (document.querySelectorAll('.start-grid article').length !== 3 ||
        $('startTitle').textContent !== '协作与批量翻译' || !$('batchBoard').hidden ||
        $('decisionCards').querySelector('.review-card') || getComputedStyle(document.documentElement).colorScheme !== 'light') return false;
    document.querySelector('#startSettings').click();
    for (let i = 0; i < 40 && !aiNotice.open; i++) await new Promise(resolve => setTimeout(resolve, 25));
    const accept = document.querySelector('#apiNoticeAccept');
    accept.click();
    return accept.disabled && accept.textContent.includes('5') && document.querySelector('#apiNotice').open &&
      document.querySelector('#providerControls').hidden && !inApiMode();
  })()`));
  await evaluate("document.querySelector('#apiNoticeCancel').click()");
  await sleep(150);
  assert.equal(await evaluate('inApiMode()'), false);
  assert.equal(await evaluate('workbenchConsent'), null);
  await evaluate("document.querySelector('#apiMode').click()");
  await sleep(5250);
  assert.equal(await evaluate("document.querySelector('#apiNoticeAccept').disabled"), false);
  await evaluate("document.querySelector('#apiNoticeAccept').click()");
  for (let i = 0; i < 40 && !await evaluate('inApiMode()'); ++i) await sleep(50);
  assert.equal(await evaluate('inApiMode()'), true);
  assert(await evaluate(`(() => {
    openGuideStep(2);
    if ($('stepCounter').textContent !== '步骤 3 / 4' || $('translationWorkspace').dataset.mode !== 'api') return false;
    const fix = $('guideFix');
    if (fix.hidden || fix.textContent !== '返回选择翻译内容' || !$('trial').disabled) return false;
    fix.click();
    return state.guideStep === 0 && !$('guideScopeBody').hidden;
  })()`));
  const queue = await evaluate(`(async () => {
    for (let i = 0; i < 50 && (state.rows.length !== 24 || !state.revision); i++)
      await new Promise(resolve => setTimeout(resolve, 20));
    async function waitForTotal(total) {
      for (let i = 0; i < 50 && state.total !== total; i++)
        await new Promise(resolve => setTimeout(resolve, 20));
      return state.total === total;
    }
    document.querySelector('#fieldPicker').open = true;
    document.querySelector('#fieldAll').click();
    if (!await waitForTotal(0)) return { phase: 'clear-fields', total: state.total };
    for (const [label, count] of [['说明', 25], ['设置名', 49]]) {
      const option = [...document.querySelectorAll('#fieldChoices label')].find(item => item.textContent === label);
      option.querySelector('input').click();
      if (!await waitForTotal(count)) return { phase: 'pick-fields', total: state.total };
    }
    await document.querySelector('#selectMatching').onclick();
    if (state.selected.size !== 49 || [...state.selected.values()].some(row => row.field === 'Text'))
      return { phase: 'select-fields', count: state.selected.size };
    document.querySelector('#fieldAll').click();
    if (!await waitForTotal(73)) return { phase: 'all-fields', total: state.total };
    document.querySelector('#fieldPicker').open = false;
    await document.querySelector('#selectMatching').onclick();
    const choices = () => document.querySelectorAll('#rows input[type=checkbox]');
    if (state.selected.size !== 73 || choices().length !== 24 || document.querySelector('#taskBar').hidden
        || !document.querySelector('#manualEditor').hidden)
      return { phase: 'select', count: state.selected.size, boxes: choices().length, status: document.querySelector('#status').textContent };
    choices()[0].click();
    state.page = 2;
    await load();
    choices()[0].click();
    await document.querySelector('#selectMatching').onclick();
    const batch = await prepareQueueBatch();
    if ($('batchBoard').hidden || $('queueCount').textContent !== '71 条' || $('batchCount').textContent !== '30 条')
      return { phase: 'batch-board' };
    if (state.selected.size !== 71 || batch.length !== 30 ||
        batch.some(row => row.id === 'row-0' || row.id === 'row-24')) return { phase: 'exclude', count: state.selected.size, batch };
    await document.querySelector('#apiDraftView').onclick();
    if (state.selected.size !== 71 || !showingDraft() || !document.querySelector('#pageSelection').hidden) return { phase: 'draft' };
    const fetchFromHost = window.fetch;
    let sent;
    window.fetch = (path, ...options) => {
      if (path === '/api/models')
        return Promise.resolve(new Response(JSON.stringify({ models: ['fixture-model'] }), { status: 200 }));
      if (path !== '/api/f12/translate') return fetchFromHost.call(window, path, ...options);
      sent = JSON.parse(options[0].body).edits;
      const values = sent.slice(0, 2).map(row => ({ id: row.id, group: row.group, text: '模拟译文' }));
      return Promise.resolve(new Response(JSON.stringify({ values, failed: 28 }), { status: 200 }));
    };
    try {
      openGuideStep(2);
      if ($('guideFix').hidden || $('guideFix').textContent !== '返回设置翻译平台' || !$('trial').disabled)
        return { phase: 'missing-provider-key' };
      $('guideFix').click();
      if (state.guideStep !== 1 || $('providerControls').hidden) return { phase: 'provider-help' };
      document.querySelector('#key').value = 'fixture-never-send';
      document.querySelector('#key').dispatchEvent(new Event('input'));
      document.querySelector('#model').value = 'manual-model';
      openGuideStep(2);
      if (!$('guideFix').hidden || !$('guideBudget').textContent.includes('网页草稿'))
        return { phase: 'ready-hint' };
      await document.querySelector('#modelRefresh').onclick();
      if (document.querySelector('#modelList').options[0]?.value !== 'fixture-model' ||
          document.querySelector('#model').value !== 'manual-model') return { phase: 'models' };
      await document.querySelector('#translate').onclick();
      const next = await prepareQueueBatch();
      return { sent: sent?.length, remaining: state.selected.size, edited: state.edits.size, draft: showingDraft(),
        next: next.length, rotatesFailures: !!sent && !next.some(row => row.id === sent[2].id) };
    } finally {
      window.fetch = fetchFromHost;
    }
  })()`);
  assert.deepEqual(queue, { sent: 30, remaining: 69, edited: 2, draft: true, next: 30, rotatesFailures: true });
  const overflowing = await evaluate(`(() => {
    const root = document.documentElement;
    openGuideStep(2);
    const previous = root.style.zoom;
    root.style.zoom = '200%';
    try {
      return ['apiStop', 'translate', 'cancel', 'clear', 'apiMode'].filter(id => {
        const button = document.getElementById(id);
        return button.getClientRects().length && button.scrollWidth > button.clientWidth + 1;
      });
    } finally { root.style.zoom = previous; }
  })()`);
  assert.deepEqual(overflowing, []);
  await evaluate('setAiStop(true)');
  assert.equal(await evaluate("document.querySelector('#translate').disabled"), true);
  assert.equal(await evaluate("document.querySelector('#apiStop').textContent"), '恢复 API');
  assert.equal(await evaluate("document.querySelector('#cfgApiStop').textContent"), '恢复 API');
  await evaluate('setAiStop(false)');
  assert.equal(await evaluate("document.querySelector('#apiStop').textContent"), '紧急停止 API');
  await evaluate("state.dirty = false; switchWorkMode('manual')");
  await evaluate("switchWorkMode('api')");
  assert(await evaluate("!aiNotice.open && inApiMode() && Boolean(workbenchConsent)"));
  assert(await evaluate(`(async () => {
    $('glossaryTab').click();
    for (let i=0; i<60 && !glossary.doc; i++) await new Promise(r => setTimeout(r, 25));
    if (!glossary.doc || $('glossaryPanel').hidden || !$('translationWorkspace').hidden || !$('startCards').hidden) return false;
    updateView();
    if ($('f12Tab').getAttribute('aria-pressed') !== 'false') return false;
    $('glossaryProbe').value = 'Test';
    await $('glossaryCheck').onclick();
    return !!$('glossaryHits').textContent && $('glossaryCheck').closest('.lexicon-options') !== null;
  })()`));
  await evaluate("document.querySelector('#cfgTab').click()");
  assert(await evaluate("!$('cfgFile').disabled && $('cfgApiControls').hidden && $('cfgDetected').textContent === '0' && $('glossaryPanel').hidden"));
  await evaluate("document.querySelector('#cfgEnableApi').onclick()");
  assert(await evaluate("!aiNotice.open && Boolean(cfgConsent) && cfgConsent !== workbenchConsent && !document.querySelector('#cfgApiControls').hidden"));
  await evaluate("document.querySelector('#f12Tab').click()");
  assert.equal(await evaluate('cfgConsent'), null);
  assert(await evaluate(`(() => {
    state.dirty = false;
    const fetchFromHost = window.fetch;
    // Simulate browsers that drop the pagehide request as a tab closes.
    window.fetch = (path, ...options) => path === '/api/browser-tab' && options[0]?.keepalive
      ? Promise.resolve(new Response(null, { status: 204 }))
      : fetchFromHost.call(window, path, ...options);
    return browserLease?.readyState === WebSocket.OPEN;
  })()`));
  const appExit = new Promise(resolve => app.once('exit', resolve));
  const closed = await fetch(`http://127.0.0.1:${debugPort}/json/close/${targets.find(target => target.type === 'page').id}`);
  assert(closed.ok, 'Chromium closed the last workbench tab');
  assert.equal(await Promise.race([appExit, sleep(5500).then(() => 'still running')]), 0);
  console.log('PASS: Chromium onboarding, step navigation, glossary, Fika moderation, mandatory API entry consent, CFG gating, cross-page queue, API stop/resume, 200% controls and last-tab exit.');
} finally {
  connection?.close();
  chrome?.kill();
  app.kill();
}
