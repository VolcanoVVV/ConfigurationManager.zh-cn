'use strict';

const $ = id => document.getElementById(id);
const session = document.querySelector('meta[name=workbench-session]').content;
const captions = { f12: 'F12 设置汉化', server: '服务端游戏文本' };
const fieldNames = { PluginName: '插件名', Category: '分类', DispName: '设置名', Description: '说明', Enum: '枚举', EnumValue: '枚举', Text: '自定义文本' };
const layerNames = { manual: '人工', ai: 'AI', machine: '机翻' };
const state = { view: 'f12', domain: 'f12', workMode: 'manual', layer: 'manual', page: 1, revision: '',
  rows: [], previewRows: [], groups: [], fields: [], focus: null, selected: new Map(), edits: new Map(), editRows: new Map(),
  excluded: new Set(), previous: null, dirty: false, query: 0, busy: null, saving: false, picking: false, exchange: [], syncKey: '',
  guideStep: 0, manualStep: 0, trialDone: false, failedBatch: [], resultSummary: '' };
let providers = { ai: [], machine: [] };
const cfg = { input: null, plan: null, values: new Map(), failures: new Map(), busy: null, reading: false, dirty: false, page: 1 };
let checkingSync = false;
let hostStopped = false;
let browserTab = crypto.randomUUID();
let browserLease = null;
let reconnectLease = null;
let serverConnection = { id: null, locked: false };
let directBusy = false;
let indexTimer, indexRequest;
let draftNeedsCheck = false;
let directProbe = null;
let directManualKey = false;
let aiPaused = false;
let aiStopPending = false;
let aiStopUnconfirmed = false;
const aiNotice = $('apiNotice');
let noticePending = false;
let noticeNavigation = 0;
let workbenchConsent = null;
let cfgConsent = null;

function releaseApiConsent(scope, consent) {
  if (consent) api('api-consent', { action: 'leave', scope, consent }, undefined, true).catch(() => {});
}

async function confirmPaidApi(scope, description) {
  if (noticePending) return null;
  noticePending = true;
  const navigation = noticeNavigation;
  let result;
  try {
    result = await api('api-consent', { action: 'open', scope });
    if (typeof result.consent !== 'string') throw new Error('未收到本机工作台的 API 确认凭证。');
  } catch (error) {
    noticePending = false;
    (scope === 'cfg' ? cfgSay : say)(error.message);
    return null;
  }
  const consent = result.consent;
  if (navigation !== noticeNavigation || hostStopped) {
    noticePending = false;
    releaseApiConsent(scope, consent);
    return null;
  }
  if (result.accepted === true) {
    noticePending = false;
    return consent;
  }
  const accept = $('apiNoticeAccept');
  const context = $('apiNoticeContext');
  const deadline = performance.now() + 5000;
  let accepted = false;
  let closed = false;
  let submitting = false;
  context.textContent = description;
  $('apiNoticeText').textContent = result.text;
  const update = () => {
    const remaining = Math.max(0, Math.ceil((deadline - performance.now()) / 1000));
    accept.disabled = remaining > 0 || submitting;
    accept.textContent = remaining > 0 ? `同意（${remaining} 秒）` : '同意并进入';
  };
  update();
  aiNotice.showModal();
  return new Promise(resolve => {
    const timer = setInterval(update, 100);
    aiNotice.addEventListener('close', () => {
      closed = true;
      noticePending = false;
      clearInterval(timer);
      if (!accepted) releaseApiConsent(scope, consent);
      resolve(accepted ? consent : null);
    }, { once: true });
    $('apiNoticeCancel').onclick = () => aiNotice.close('cancel');
    accept.onclick = async () => {
      if (closed || !consent || performance.now() < deadline || submitting) return;
      submitting = true;
      update();
      try {
        const response = await api('api-consent', { action: 'accept', scope, consent });
        if (response.warning) (scope === 'cfg' ? cfgSay : say)(response.warning);
        if (closed || !aiNotice.open) return;
        accepted = true;
        aiNotice.close('accept');
      } catch (error) {
        if (!closed) context.textContent = error.message;
      } finally { submitting = false; if (!closed) update(); }
    };
  });
}

function showAiStop() {
  for (const id of ['apiStop', 'cfgApiStop']) {
    const button = $(id);
    button.textContent = aiStopUnconfirmed ? '重试停止 API' : aiPaused ? '恢复 API' : '紧急停止 API';
    button.setAttribute('aria-pressed', String(aiPaused));
    button.disabled = aiStopPending;
  }
  updateButtons();
  renderCfg();
}

async function setAiStop(paused) {
  if (aiStopPending) return;
  aiStopPending = true;
  if (paused) {
    noticeNavigation++;
    aiPaused = true;
    if (aiNotice.open) aiNotice.close('cancel');
    cfg.busy?.abort();
    if (state.busyMode === 'ai') state.busy?.abort();
  }
  showAiStop();
  try {
    const result = await api('ai-stop', { paused });
    aiPaused = result.paused;
    aiStopUnconfirmed = false;
    const status = paused ? '已暂停新的 API 翻译。已经送达的请求可能计费。' : '已恢复 API 翻译。';
    say(status);
    cfgSay(status);
  } catch (error) {
    aiStopUnconfirmed = paused;
    const status = '本地停止状态未确认：' + error.message;
    say(status);
    cfgSay(status);
  } finally { aiStopPending = false; showAiStop(); }
}

$('apiStop').onclick = () => setAiStop(aiStopUnconfirmed || !aiPaused);
$('cfgApiStop').onclick = $('apiStop').onclick;
$('apiNoticeStop').onclick = () => setAiStop(true);
let connectionRequest = 0;

function serverBlocked() {
  return state.domain === 'server' && (!serverConnection.id || serverConnection.locked);
}

function sourceBlocked() {
  return state.domain === 'server' && (draftNeedsCheck || serverConnection.sourceIndex?.blocked === true);
}

function stopIndexCheck() {
  clearTimeout(indexTimer);
  indexTimer = null;
  indexRequest?.abort();
}

function scheduleIndexCheck() {
  const index = serverConnection.sourceIndex;
  if (!serverConnection.direct || !index?.waiting || hostStopped || document.hidden) {
    stopIndexCheck();
    return;
  }
  if (indexTimer || indexRequest) return;
  const indexSession = serverConnection.indexSession;
  indexTimer = setTimeout(async () => {
    indexTimer = null;
    if (document.hidden || hostStopped || indexSession !== serverConnection.indexSession) return;
    if (directBusy || state.busy || state.saving || pending.busy) return scheduleIndexCheck();
    const controller = indexRequest = new AbortController();
    try {
      await api('direct/refresh', { indexSession }, controller.signal);
    } catch (error) {
      if (!controller.signal.aborted) say(error.message);
    } finally {
      indexRequest = null;
    }
    if (!controller.signal.aborted && indexSession === serverConnection.indexSession) await refreshInBackground();
    scheduleIndexCheck();
  }, Math.max(1, index.retryAfterSeconds || 2) * 1000);
}

function updateWorkspaceVisibility() {
  const auxiliaryVisible = !$('glossaryPanel').hidden || !$('cfgPanel').hidden;
  const blocked = serverBlocked();
  $('translationSummary').hidden = auxiliaryVisible || blocked;
  $('translationWorkspace').hidden = auxiliaryVisible || blocked;
  $('batchBoard').hidden = auxiliaryVisible || blocked || !inApiMode();
  const message = serverConnection.sourceIndex?.message;
  const review = state.domain === 'server' && draftNeedsCheck && !blocked;
  $('recheckServerDraft').hidden = auxiliaryVisible || !review;
  $('recheckServerDraft').disabled = !!serverConnection.sourceIndex?.blocked;
  $('serverNotice').hidden = auxiliaryVisible || (!blocked && !review && !(state.domain === 'server' && message));
  $('serverNotice').textContent = !blocked ? [message, review ? '目录已更新。草稿已保留，请重新核对原文和来源。' : ''].filter(Boolean).join(' ') : serverConnection.id
    ? '当前服务器已启用 Fika。请在游戏内 F12 验证服务端管理员密钥，验证后本页会自动解锁。'
    : '当前游戏未连接支持网页工作台的 SimpleTranslatorCS。';
  $('reload').hidden = auxiliaryVisible;
  $('reload').textContent = state.domain === 'server' && serverConnection.direct ? '刷新可翻译文本' : '刷新快照与回执';
}

async function refreshServerConnection() {
  const request = ++connectionRequest;
  const next = await api('server-connection');
  if (request !== connectionRequest) return false;
  const changed = next.id !== serverConnection.id || next.locked !== serverConnection.locked ||
    next.direct !== serverConnection.direct || next.fika !== serverConnection.fika || next.indexSession !== serverConnection.indexSession;
  if (next.indexSession !== serverConnection.indexSession) stopIndexCheck();
  const indexChanged = JSON.stringify(next.sourceIndex) !== JSON.stringify(serverConnection.sourceIndex);
  if (state.domain === 'server' && (next.id !== serverConnection.id || next.direct !== serverConnection.direct)) {
    state.selected.clear();
    state.excluded.clear();
  }
  if (serverConnection.reviewSession !== next.reviewSession) {
    pending.receipts = [];
    $('decisionCards').replaceChildren();
  }
  serverConnection = next;
  scheduleIndexCheck();
  if (indexChanged) {
    $('pendingIndex').textContent = next.sourceIndex?.message || '';
    $('pendingIndex').hidden = !$('pendingIndex').textContent;
    pendingControls();
    updateButtons();
  }
  $('boardConnection').textContent = next.direct ? '管理员直连 · ' + next.address :
    next.id ? '游戏连接 · 服务端草稿请回到 F12 确认。' : '联机投稿与审核、跨页批量翻译和术语校对';
  $('boardAdmin').textContent = next.reviewSession ? '可审核' : next.direct ? '已直连' : '需直连';
  $('adminHint').textContent = next.reviewSession ? '查看本页待审、已过期和本次处理回执。批准前可修改译文。'
    : next.direct ? '当前连接未提供审核功能。可以管理连接或切换服务器。'
    : '服主可直接连接 SPT，无需启动游戏。核对投稿后批准或拒绝。';
  $('boardServer').textContent = next.locked ? '需验证' : next.direct ? '管理员' : next.id ? '游戏快照' : '未连接';
  $('pendingTab').hidden = !next.reviewSession;
  $('startAdmin').textContent = next.reviewSession ? '审核玩家投稿' : next.direct ? '管理服务端连接' : '连接服务端';
  $('startGame').textContent = next.direct ? '翻译服务端文本' : '打开游戏文本';
  $('startGameHint').textContent = next.direct ? '管理员直连 · 选择来源、试译并保存草稿，确认后发布到当前服务端。'
    : standalone ? '连接 SPT 后可按来源选择物品、任务或商人文本。支持人工、AI 和机翻。'
    : !next.id ? '请先进入游戏主菜单，在 F12 刷新网页服务端快照。服主也可以直接连接。'
    : '选择词条并保存草稿。回到 F12 预览投稿，由服主审核。';
  if (!next.locked && next.sourceIndex?.message) $('startGameHint').textContent = next.sourceIndex.message;
  if ($('pendingDialog').open && pending.session !== next.reviewSession && !pending.busy) $('pendingDialog').close();
  $('serverReviewOption').hidden = !next.id;
  $('serverReviewOption').disabled = !next.id;
  if (state.domain === 'server' && changed) {
    state.query++;
    if (serverBlocked()) state.busy?.abort();
    if (!next.id && !state.dirty && !state.busy && !state.saving && $('glossaryPanel').hidden && $('cfgPanel').hidden)
      switchView('f12');
  }
  updateWorkspaceVisibility();
  return changed;
}

function syncKey(revision, draftId, receiptId, receiptState, receiptDetail) {
  return JSON.stringify([revision || '', draftId || '', receiptId || '', receiptState || '', receiptDetail || '']);
}

function say(text) { $('status').textContent = text; }
function keyOf(row) { return JSON.stringify([row.group, row.id]); }
function inApiMode() { return state.workMode === 'api'; }
function showingDraft() { return state.view === 'review' && $('reviewScope').value === 'draft'; }
function currentLayer() {
  return !inApiMode() || (state.domain === 'server' && !serverConnection.direct) ? 'manual' : $('mode').value;
}
function draftMode(draft) { return draft?.workMode || (draft?.layer === 'manual' ? 'manual' : 'api'); }
function draftLimit() { return state.domain === 'server' ? 30 : 100; }
let sourceScope = null;
let fieldScope = null;
const inScope = (scope, id) => scope === null || scope.has(id);
const rowInScope = row => inScope(sourceScope, row.group) && inScope(fieldScope, row.field ?? '');
function fieldName(value) { return Object.hasOwn(fieldNames, value) ? fieldNames[value] : value || '文本'; }
function option(value, name) { return new Option(name, value); }
function setOptions(id, options, selected) {
  const select = $(id);
  select.replaceChildren(...options);
  if ([...select.options].some(item => item.value === selected)) select.value = selected;
}
async function api(path, body, signal, keepalive = false) {
  const headers = { 'X-Workbench-Session': session };
  if (body) headers['Content-Type'] = 'application/json';
  const response = await fetch('/api/' + path, {
    method: body ? 'POST' : 'GET', headers, body: body ? JSON.stringify(body) : undefined,
    cache: 'no-store', credentials: 'omit', redirect: 'error', signal, keepalive
  });
  const data = await response.json().catch(() => ({}));
  if (!response.ok) {
    if (path === 'direct/publish' || path === 'direct/decision') await refreshServerConnection().catch(() => {});
    throw new Error(data.error || '本地连接失败，请重新打开工作台。');
  }
  return data;
}

function renewBrowserTab() {
  if (browserTab && !hostStopped && (!browserLease || browserLease.readyState !== WebSocket.OPEN))
    api('browser-tab', { id: browserTab, open: true }).catch(() => {});
}
function openBrowserLease() {
  if (!browserTab || hostStopped || browserLease) return;
  const id = browserTab;
  const url = new URL('/browser-lease?id=' + id, window.location.href);
  url.protocol = 'ws:';
  try {
    const socket = new WebSocket(url, session);
    browserLease = socket;
    socket.addEventListener('close', () => {
      if (browserLease !== socket) return;
      browserLease = null;
      if (browserTab === id && !hostStopped) reconnectLease = window.setTimeout(openBrowserLease, 500);
    });
  } catch {
    // The heartbeat remains available if the browser cannot open a socket.
  }
}

window.addEventListener('pagehide', event => {
  stopIndexCheck();
  noticeNavigation++;
  if (!event.persisted) {
    releaseApiConsent('workbench', workbenchConsent);
    releaseApiConsent('cfg', cfgConsent);
    if (aiNotice.open) aiNotice.close('cancel');
  }
  if (!browserTab) return;
  const id = browserTab;
  browserTab = null;
  if (!hostStopped) api('browser-tab', { id, open: false }, undefined, true).catch(() => {});
  clearTimeout(reconnectLease);
  browserLease?.close();
  browserLease = null;
});
window.addEventListener('pageshow', event => {
  if (!event.persisted) return;
  browserTab = crypto.randomUUID();
  openBrowserLease();
  renewBrowserTab();
});
function discardConfirmed() {
  return !state.dirty || window.confirm('当前页面有未保存修改。继续会放弃这些修改。');
}
function updateButtons() {
  const apiMode = inApiMode();
  const machine = apiMode && $('mode').value === 'machine';
  const step = apiMode ? state.guideStep : state.manualStep;
  $('stepCounter').textContent = '步骤 ' + (step + 1) + ' / ' + (apiMode ? 4 : 3);
  $('translationWorkspace').dataset.mode = machine ? 'machine' : apiMode ? 'api' : 'manual';
  const working = !!state.busy || state.saving || state.picking;
  const count = Math.min(state.selected.size, 30, Math.max(0, draftLimit() - state.edits.size));
  $('taskBar').hidden = $('apiGuide').hidden = !apiMode;
  $('batchBoard').hidden = !apiMode || $('translationWorkspace').hidden;
  $('queueCount').textContent = state.selected.size + ' 条';
  $('draftCount').textContent = state.edits.size + ' / ' + draftLimit() + (state.dirty ? ' · 未保存' : '');
  $('batchCount').textContent = count + ' 条';
  $('boardScope').disabled = working;
  $('boardDraft').disabled = working || (!state.edits.size && !showingDraft());
  $('boardDraft').textContent = showingDraft() ? '返回待翻译' : '校对草稿';
  $('manualGuide').hidden = apiMode;
  $('apiSelection').hidden = !apiMode;
  $('pageSelection').hidden = $('selectMatching').hidden = showingDraft();
  $('manualMode').setAttribute('aria-pressed', !apiMode);
  $('apiMode').setAttribute('aria-pressed', apiMode && !machine);
  $('machineMode').setAttribute('aria-pressed', machine);
  $('manualMode').disabled = $('apiMode').disabled = $('machineMode').disabled = working;
  $('apiStop').hidden = $('mode').value !== 'ai' && state.busyMode !== 'ai';
  $('counts').textContent = (apiMode ? '队列 ' + state.selected.size + ' 条 · ' : '') +
    '草稿 ' + state.edits.size + ' / ' + draftLimit();
  $('manualSave').disabled = $('save').disabled = draftNeedsCheck || state.edits.size === 0 || !state.dirty || working || !state.revision;
  $('save').hidden = !apiMode;
  $('directPublish').hidden = state.domain !== 'server' || !serverConnection.direct;
  $('directPublish').textContent = serverConnection.fika ? '发布给全服' : '保存到游戏';
  $('directPublish').disabled = sourceBlocked() || !state.previous || state.receiptId === state.previous || state.dirty || working ||
    !state.revision || state.draftRevision !== state.revision || state.savedMode !== state.workMode || state.savedLayer !== state.layer;
  $('translate').textContent = state.trialDone && state.selected.size > count && count > 0 ? '翻译下一批' :
    machine ? '开始机器翻译' : '批量翻译';
  $('translate').title = count ? ('本批最多 ' + count + ' 条') : '请选中待译条目，或先应用当前草稿。';
  $('promptBtn').disabled = !apiMode || count === 0 || working;
  $('import').disabled = !apiMode || working || !state.exchange.length;
  $('selectMatching').disabled = !state.total || working || !state.revision;
  $('apiDraftView').disabled = working;
  $('apiDraftView').textContent = showingDraft() ? '返回待翻译' : '校对草稿';
  $('clear').disabled = working || (!state.selected.size && !state.excluded.size);
  $('cancel').disabled = !state.busy;
  const selectable = state.rows.filter(row => !row.removed && !protectedRow(row) && row.stamp);
  $('pageSelect').disabled = working || !selectable.length;
  $('pageSelect').checked = selectable.length > 0 && selectable.every(row => state.selected.has(keyOf(row)));
  $('pageSelect').indeterminate = !$('pageSelect').checked && selectable.some(row => state.selected.has(keyOf(row)));
  updateManualGuide(apiMode, working);
  updateApiGuide(apiMode, working, count);
}
const manualSteps = [['manualScope', 'manualScopeBody'], ['manualEdit', 'manualEditor'], ['manualResult', 'draftActions']];
function updateManualGuide(apiMode, working) {
  const local = state.domain === 'f12';
  $('manualScope').textContent = local ? '1. 定位原文' : '1. 选择来源';
  $('manualEdit').textContent = local ? '2. 编辑与预览' : '2. 校对与回填';
  $('manualResult').textContent = local ? '3. 显示与文件' : '3. 应用与核查';
  $('manualScopeSummary').textContent = state.focus?.name || '选一条原文';
  $('manualResultSummary').textContent = state.dirty ? '有修改待保存' : state.resultSummary ||
    (state.previous && state.draftRevision === state.revision && state.savedMode === 'manual' && state.receiptId !== state.previous
      ? '草稿已保存' : '查看生效方式');
  for (const [index, [button, body]] of manualSteps.entries()) {
    $(button).setAttribute('aria-expanded', String(!apiMode && state.manualStep === index));
    $(button).disabled = working;
    if (body !== 'draftActions' || !apiMode) $(body).hidden = apiMode || state.manualStep !== index;
  }
}
for (const [index, [button]] of manualSteps.entries()) $(button).onclick = () => {
  if (inApiMode() || state.busy || state.saving || state.picking) return;
  state.manualStep = index;
  updateButtons();
};
const guideSteps = [['guideScope', 'guideScopeBody'], ['guideProvider', 'providerControls'],
  ['guideSend', 'guideSendBody'], ['guideResult', 'draftActions']];
function selectedProvider() {
  return providers[$('mode').value].find(item => item.id === $('provider').value);
}
function providerIssue(provider) {
  if (!provider) return '请选择供应商';
  if (provider.keyRequired && !$('key').value.trim()) return '请填写翻译平台 API 密钥';
  if (provider.appIdRequired && !$('appId').value.trim()) return '请填写供应商的应用 ID';
  if ($('mode').value === 'ai' && !$('model').value.trim()) return '请选择或填写模型';
  return '';
}
function updateApiGuide(apiMode, working, count) {
  const step = state.guideStep;
  const provider = selectedProvider();
  const issue = providerIssue(provider);
  const ai = $('mode').value === 'ai';
  const ready = apiMode && !sourceBlocked() && !working && count > 0 && !issue && !!workbenchConsent && (!ai || (!aiPaused && !aiStopPending));
  for (const [index, [button, body]] of guideSteps.entries()) {
    $(button).setAttribute('aria-expanded', String(step === index));
    $(button).disabled = working;
    if (body !== 'draftActions' || apiMode) $(body).hidden = !apiMode || step !== index;
  }
  $('guideNext').disabled = working || !state.selected.size;
  $('guideReview').disabled = working || !!issue || !count;
  $('guideScopeSummary').textContent = state.selected.size ? `已选 ${state.selected.size} 条` : '选择待翻译文本';
  $('guideProviderSummary').textContent = issue || [provider?.name, ai ? $('model').value.trim() : ''].filter(Boolean).join(' · ');
  $('guideScope').textContent = ai ? '1. 翻译内容' : '1. 翻译范围';
  $('guideSendSummary').textContent = ai ? state.trialDone ? '已试译' : '建议先小批试译' : '核对范围与保存方式';
  $('guideResult').textContent = ai ? '4. 校对结果' : '4. 结果与显示';
  $('guideResultSummary').textContent = state.resultSummary || (state.edits.size ? `${state.edits.size} 条草稿` : '等待译文');
  const full = state.edits.size >= draftLimit();
  const fixStep = full ? 3 : !count ? 0 : issue ? 1 : null;
  const fix = $('guideFix');
  fix.hidden = fixStep === null;
  fix.disabled = working;
  fix.textContent = full ? '去校对并保存草稿' : !count ? '返回选择翻译内容' : '返回设置翻译平台';
  fix.onclick = () => full ? run(() => toggleApiDraft(true)) : openGuideStep(fixStep);
  $('guideBudget').textContent = full ? '草稿已满。请先校对并保存这一批，再处理剩余条目。'
    : !count ? '尚未选择原文。先勾选想翻译的条目。' : issue || (ai && aiPaused ? 'API 已暂停。要开始新任务，请点击“恢复 API”。'
    : `本机网页工作台将向 ${provider.name} 发送最多 ${count} 条原文，结果先进入网页草稿。${ai ? `最多请求 ${$('requests').value || 12} 次，Token 预算 ${Number($('tokens').value) || '默认值'}。` : ''}实际费用以供应商账单为准。`);
  $('trial').textContent = `试译 ${Math.min(5, count) || 5} 条`;
  $('trial').classList.toggle('primary', !state.trialDone);
  $('translate').classList.toggle('primary', !ai || state.trialDone);
  $('trial').hidden = !ai;
  $('translate').hidden = step !== 2;
  $('trial').disabled = $('translate').disabled = !ready;
  $('guideResultActions').hidden = !apiMode;
  $('retryBatch').hidden = !state.failedBatch.some(key => state.selected.has(key));
  $('retryBatch').disabled = !ready;
  $('guideContinue').disabled = working || !state.selected.size;
  $('guidePreview').hidden = !ai || !count || showingDraft();
}
function openGuideStep(step) {
  if (!inApiMode() || state.busy || state.saving || state.picking) return;
  state.guideStep = step;
  if (step === 0 && showingDraft()) run(() => toggleApiDraft(false));
  if (step === 2) $('guidePreview').open = false;
  updateButtons();
}
for (const [step, [button]] of guideSteps.entries()) $(button).onclick = () => openGuideStep(step);
$('guideNext').onclick = () => openGuideStep(1);
$('guideReview').onclick = $('guideContinue').onclick = () => openGuideStep(2);
for (const id of ['key', 'model', 'appId', 'requests', 'tokens']) $(id).addEventListener('input', updateButtons);
function editValue(row) { return state.edits.get(keyOf(row))?.text ?? row[state.layer] ?? ''; }
function patch(row, text) {
  const key = keyOf(row);
  if (text === (row[state.layer] || '') && row.source !== undefined) {
    state.edits.delete(key);
    state.editRows.delete(key);
  } else {
    state.edits.set(key, { id: row.id, group: row.group, text });
    state.editRows.set(key, row);
  }
  state.dirty = true;
  updateButtons();
}
function protectedRow(row) {
  return row.manualOnly || (row.aiOnly && $('mode').value === 'machine');
}
function selectRow(row, checked) {
  if (row.removed || protectedRow(row) || !row.stamp) return;
  $('guidePreview').open = false;
  const key = keyOf(row);
  if (checked) {
    state.selected.set(key, { id: row.id, group: row.group, field: row.field ?? '', stamp: row.stamp });
    state.excluded.delete(key);
  } else {
    state.selected.delete(key);
    state.excluded.add(key);
  }
}
function node(tag, className, text) {
  const result = document.createElement(tag);
  if (className) result.className = className;
  if (text !== undefined) result.textContent = text;
  return result;
}
function settingUnit(row) {
  const last = row.id.lastIndexOf('|');
  return row.id.startsWith('setting|') && last > 'setting|'.length ? row.id.slice(0, last) : row.id;
}
function effective(row) {
  for (const layer of ['manual', 'ai', 'machine']) {
    const value = (layer === state.layer ? editValue(row) : row[layer])?.trim();
    if (value) return { value, layer };
  }
  return { value: row.source || '', layer: '' };
}
function previewText(row) {
  const language = $('previewLanguage').value;
  return language === 'en' ? row.source : effective(row).value;
}
function isFocused(row) { return state.focus !== null && keyOf(row) === keyOf(state.focus); }
function fieldButton(row, text, className) {
  const button = node('button', className, text);
  button.type = 'button';
  button.title = fieldName(row.field) + ' · ' + (row.source || '');
  button.dataset.rowKey = keyOf(row);
  button.setAttribute('aria-pressed', isFocused(row));
  button.onclick = () => focusRow(row);
  return button;
}
function previewButton(row, className) {
  const text = previewText(row);
  const button = fieldButton(row, text, className);
  if ($('previewLanguage').value === 'both' && row.source && text !== row.source)
    button.append(node('span', 'f12-original', row.source));
  return button;
}
const collapsedCategories = new Set();
function focusRow(row) {
  state.focus = row;
  if (!inApiMode()) state.manualStep = 1;
  for (const button of $('rows').querySelectorAll('button[data-row-key]'))
    button.setAttribute('aria-pressed', button.dataset.rowKey === keyOf(row));
  renderEditor();
  if (window.matchMedia('(max-width: 900px)').matches) $('editorTitle').scrollIntoView({ block: 'start' });
}
function updateEffective() {
  const row = state.focus;
  if (row === null) return;
  const display = effective(row);
  $('editorEffective').textContent = state.domain === 'f12'
    ? '预览使用' + (display.layer ? layerNames[display.layer] + '层' : '原文') + ' · ' + display.value
    : serverConnection.direct ? '修改后保存草稿，再确认发布。' : '修改后保存草稿，再回游戏确认玩家投稿。';
}
function renderEditor() {
  const row = inApiMode() ? null : state.focus;
  $('editorEmpty').hidden = row !== null;
  $('editor').hidden = row === null;
  if (row !== null) {
    const related = state.view === 'f12'
      ? state.previewRows.filter(candidate => candidate.group === row.group && settingUnit(candidate) === settingUnit(row))
      : [row];
    $('editorFields').replaceChildren(...related.map(candidate =>
      fieldButton(candidate, fieldName(candidate.field), 'editor-field')));
    $('editorSource').textContent = row.source;
    $('editorText').value = editValue(row);
    updateEffective();
  }
  updateButtons();
}
function renderPreview(root, group, previewRows) {
  const frame = node('div', 'f12-frame');
  const heading = node('div', 'f12-title');
  const plugin = previewRows.find(row => row.id === 'plugin-name');
  if (plugin) heading.append(previewButton(plugin, 'f12-plugin'));
  else if (previewRows.length) heading.append(node('strong', '', previewRows[0].name));
  frame.append(heading);

  const units = new Map();
  for (const row of previewRows) {
    if (row.id === 'plugin-name') continue;
    const unit = settingUnit(row);
    if (!units.has(unit)) units.set(unit, []);
    units.get(unit).push(row);
  }
  const categories = new Map();
  for (const fields of units.values()) {
    const category = fields.find(row => row.field === 'Category');
    const label = category ? previewText(category) : fields[0].id.startsWith('setting|') ? '常规设置' : '其他可翻译文本';
    const key = JSON.stringify([group, category?.source || label, label]);
    if (!categories.has(key)) {
      const section = node('section', 'f12-category');
      const bar = node('div', 'f12-category-bar');
      const collapsed = collapsedCategories.has(key);
      const toggle = node('button', 'f12-collapse', collapsed ? '+' : '−');
      toggle.setAttribute('aria-label', (collapsed ? '展开 ' : '折叠 ') + label);
      toggle.setAttribute('aria-expanded', !collapsed);
      toggle.onclick = () => {
        if (collapsedCategories.has(key)) collapsedCategories.delete(key);
        else collapsedCategories.add(key);
        renderRows();
      };
      bar.append(toggle, category ? previewButton(category, 'f12-category-title') : node('h3', 'f12-category-title', label));
      section.append(bar);
      frame.append(section);
      categories.set(key, section);
    }
    if (collapsedCategories.has(key)) continue;
    const item = node('div', 'f12-setting');
    const name = fields.find(row => row.field === 'DispName');
    const description = fields.find(row => row.field === 'Description');
    if (name) item.append(previewButton(name, 'f12-setting-name'));
    if (description) item.append(previewButton(description, 'f12-description'));
    for (const row of fields.filter(row => row !== name && row !== description && row !== category))
      item.append(previewButton(row, 'f12-setting-name'));
    if (fields.length === 1 && category) item.append(previewButton(category, 'f12-setting-name'));
    if (fields.some(row => state.selected.has(keyOf(row))))
      item.append(node('span', 'selection-mark', '已选'));
    categories.get(key).append(item);
  }
  root.append(frame);
}
const collapsedPlugins = new Set();
function renderPluginList(root) {
  const language = $('previewLanguage').value;
  const visible = new Map();
  for (const row of state.previewRows) {
    if (!visible.has(row.group)) visible.set(row.group, []);
    visible.get(row.group).push(row);
  }
  for (const group of state.groups) {
    const rows = visible.get(group.id);
    if (!rows) continue;
    const original = group.name || group.id;
    const titleRow = rows.find(row => row.id === 'plugin-name');
    const localized = titleRow ? effective(titleRow).value : group.localizedName || original;
    const open = !collapsedPlugins.has(group.id);
    const title = (language === 'en' ? original : language === 'zh' || original === localized ? localized : original + ' · ' + localized)
        + (group.version ? '  ' + group.version : '');
    const section = node('section', 'plugin-block');
    const button = node('button', 'plugin-heading', title);
    button.title = group.id;
    button.setAttribute('aria-expanded', String(open));
    button.append(node('span', 'plugin-marker', open ? '收起' : '…'));
    button.onclick = () => {
      if (open) collapsedPlugins.add(group.id);
      else collapsedPlugins.delete(group.id);
      renderRows();
    };
    section.append(button);
    if (open) {
      renderPreview(section, group.id, rows);
    }
    root.append(section);
  }
  if (!visible.size) root.append(node('p', 'empty', '当前来源没有匹配的文字。'));
}
function renderReview(root) {
  const wrap = node('div', 'table-wrap');
  const table = node('table', 'review-table');
  const selectable = inApiMode() && !showingDraft();
  const editing = inApiMode() && showingDraft();
  const header = node('tr');
  if (selectable) header.append(node('th', '', '选中'));
  header.append(node('th', '', '原文与变化'), node('th', '', editing ? '译文（可编辑）' : '当前译文'));
  const head = node('thead'); head.append(header); table.append(head);
  const body = node('tbody');
  for (const row of state.rows) {
    const tr = node('tr');
    if (selectable) {
      const pick = node('td');
      const checkbox = node('input');
      checkbox.type = 'checkbox';
      checkbox.disabled = !!row.removed || protectedRow(row) || !row.stamp;
      checkbox.checked = state.selected.has(keyOf(row));
      checkbox.setAttribute('aria-label', '选中 ' + row.source);
      checkbox.onchange = () => {
        if (!state.busy && !state.saving && !state.picking) selectRow(row, checkbox.checked);
        checkbox.checked = state.selected.has(keyOf(row));
        updateButtons();
      };
      pick.append(checkbox);
      tr.append(pick);
    }
    const source = node('td');
    const original = row.removed ? '当前快照中已移除' : row.source;
    source.append(node('span', 'row-meta', row.name + ' · ' + fieldName(row.field)), !inApiMode() && !row.removed
      ? fieldButton(row, original, 'review-source') : node('div', 'review-source', original));
    if (row.aiOnly && $('mode').value === 'machine') source.prepend(node('span', 'change-tag', '仅 AI 或人工'));
    if (row.manualOnly) source.prepend(node('span', 'change-tag', row.eligibility || '人工核对'));
    if (row.change) source.prepend(node('span', 'change-tag', row.change));
    if (row.previousSource && row.previousSource !== row.source)
      source.append(node('p', 'existing', '上次原文 · ' + row.previousSource));
    const target = node('td');
    if (editing) {
      const text = node('textarea');
      text.setAttribute('aria-label', '校对 · ' + row.source);
      text.rows = 2; text.maxLength = 4000; text.spellcheck = false;
      text.value = editValue(row);
      text.oninput = () => { patch(row, text.value); };
      target.append(text);
    } else {
      const current = effective(row);
      target.append(node('span', 'review-target', current.layer ? current.value : '—'));
    }
    tr.append(source, target);
    body.append(tr);
  }
  table.append(body); wrap.append(table); root.append(wrap);
}
function renderRows({ editor = true } = {}) {
  const root = $('rows');
  root.replaceChildren();
  if (!inApiMode() && state.view === 'f12' && state.groups.length) renderPluginList(root);
  else if (!state.rows.length) root.append(node('div', 'empty', sourceBlocked() ? '等待可用目录，现有译文和草稿仍保留。' : state.revision
    ? state.view === 'review' ? '当前范围没有可检查的变化或草稿。' : '没有匹配的原文。'
    : '请先在游戏中导出此工作区的原文快照。'));
  else if (state.view === 'review' || inApiMode()) renderReview(root);
  else {
    for (const row of state.rows) {
      const item = node('div', 'server-row');
      item.append(node('span', 'row-meta', row.name + ' · ' + fieldName(row.field)), previewButton(row, 'server-text'));
      root.append(item);
    }
  }
  if (editor) renderEditor();
  else updateButtons();
}
function catalogParams() {
  const reviewing = state.view === 'review';
  const review = reviewing && !showingDraft()
    ? $('reviewScope').value === 'updates' ? 'updates'
      : state.domain === 'server' ? 'published' : state.layer === 'manual' ? 'published' : state.layer
    : '';
  const params = new URLSearchParams({ group: '', scope: sourceScope === null ? 'all' : 'selected', q: $('search').value, field: '',
    missing: String(!reviewing && $('missing').checked), page: String(state.page),
    view: !inApiMode() && state.view === 'f12' ? 'preview' : '', review });
  if (sourceScope !== null) for (const source of sourceScope) params.append('source', source);
  if (fieldScope !== null) {
    params.set('fieldScope', 'selected');
    for (const field of fieldScope) params.append('fieldType', field);
  }
  return params;
}
async function matchingServerRows(revision, edits) {
  const valid = new Set();
  for (let start = 0; start < edits.length; start += 1000) {
    const { rows } = await api('server/selection-resolve', { revision, edits: edits.slice(start, start + 1000), recheck: true });
    for (const row of rows) valid.add(keyOf(row));
  }
  return valid;
}

$('recheckServerDraft').onclick = () => run(async () => {
  if (state.domain !== 'server' || !draftNeedsCheck || state.busy || state.saving || state.picking) return;
  const connection = serverConnection.indexSession || serverConnection.id;
  const { revision } = await api('server/status');
  if (!revision) return;
  const edits = [...state.editRows.values()].map(({ id, group, source, context }) => ({ id, group, source, context }));
  const valid = await matchingServerRows(revision, edits);
  if (connection !== (serverConnection.indexSession || serverConnection.id) || state.domain !== 'server' || !draftNeedsCheck) return;
  if (valid.size !== state.edits.size || [...state.edits.keys()].some(key => !valid.has(key))) {
    say('部分原文、来源或缺译资格已变化。已保留草稿，请复制需要的内容，再刷新并重新选择。');
    return;
  }
  if (!confirm('草稿中的英文、来源和缺译资格均已核对。将草稿转到新目录？之后仍需手动保存并确认发布。')) return;
  state.dirty = true;
  await load({ acceptRevision: revision });
});

async function load({ restore = false, background = false, acceptRevision = null } = {}) {
  if (serverBlocked()) return;
  const query = ++state.query;
  const domain = state.domain;
  const reviewing = state.view === 'review';
  const draftOnly = showingDraft();
  const params = catalogParams();
  const review = params.get('review');
  const [catalog, draftState] = await Promise.all([api(domain + '/catalog?' + params), api(domain + '/draft')]);
  if (query !== state.query || (background && !canRefreshInBackground())) return;
  if (domain === 'server' && catalog.revision && state.revision && catalog.revision !== state.revision) {
    const valid = await matchingServerRows(catalog.revision, [...state.selected.values()]);
    if (query !== state.query || (background && !canRefreshInBackground())) return;
    for (const key of state.selected.keys()) if (!valid.has(key)) state.selected.delete(key);
    if (sourceScope) {
      const groups = new Set(catalog.groups.map(group => group.id));
      for (const key of sourceScope) if (!groups.has(key)) sourceScope.delete(key);
    }
    if (state.dirty && acceptRevision !== catalog.revision) {
      draftNeedsCheck = true;
      updateWorkspaceVisibility();
      updateButtons();
      return;
    }
  }
  if (state.revision && catalog.revision !== state.revision && state.dirty && acceptRevision !== catalog.revision) {
    say('检测到新快照。当前编辑已保留，请先复制需要的译文，再刷新工作台。');
    return;
  }
  if (state.revision !== (catalog.revision || '')) {
    if (!acceptRevision) {
      state.edits.clear();
      state.editRows.clear();
    }
    state.focus = null;
    state.exchange = [];
    restore = true;
  }
  if (acceptRevision && catalog.revision === acceptRevision) draftNeedsCheck = false;
  state.revision = catalog.revision || '';
  if (!standalone && domain === 'f12') {
    $('boardLocal').textContent = catalog.available ? '已载入' : '待导出';
    $('startF12Hint').textContent = catalog.available
      ? '已读取本机快照。选择一个插件，先试译几条开关、选项或说明，再回游戏应用。'
      : '请在游戏中打开汉化工作台，进入“快照与草稿”刷新网页 F12 快照。';
  }
  state.rows = catalog.rows || [];
  state.groups = catalog.groups || [];
  state.fields = catalog.fields || [];
  state.previewRows = catalog.previewRows || [];
  if (state.focus !== null && !draftOnly) {
    const candidates = state.view === 'f12' ? state.previewRows : state.rows;
    state.focus = candidates.find(row => isFocused(row)) ?? null;
  }
  state.page = catalog.page || 1;
  const draft = draftState.draft;
  const receipt = draftState.receipt;
  state.receiptId = receipt?.id;
  state.draftRevision = draft?.revision;
  state.savedMode = draft ? draftMode(draft) : null;
  state.savedLayer = draft?.layer;
  state.syncKey = syncKey(state.revision, draft?.id, receipt?.id, receipt?.state, receipt?.detail);
  if ((draft?.id ?? null) !== state.previous && state.dirty) {
    say('磁盘草稿已由另一个页面修改，请核对后重新载入。');
  } else {
    state.previous = draft?.id ?? null;
  }
  if (restore && !state.dirty) {
    state.edits.clear();
    state.editRows.clear();
    draftNeedsCheck = false;
    if (draft && (draft.revision === state.revision || (domain === 'server' && catalog.available)) &&
        (receipt?.id !== draft.id || receipt.state === 'indexUnavailable') &&
        draftMode(draft) === state.workMode && draft.layer === state.layer) {
      draftNeedsCheck = draft.revision !== state.revision || receipt?.state === 'indexUnavailable';
      for (const row of draft.edits) {
        const group = (catalog.groups || []).find(item => item.id === row.group);
        state.edits.set(keyOf(row), { id: row.id, group: row.group, text: row.text });
        state.editRows.set(keyOf(row), {
          ...row, name: row.name || group?.name || row.group,
          field: row.field || (row.id === 'plugin-name' ? 'PluginName' : row.id.split('|').at(-1)), [draft.layer]: row.base
        });
      }
    }
  }
  renderScopes();
  $('title').textContent = reviewing ? '翻译更新' : captions[domain];
  $('sourceInfo').textContent = catalog.available
    ? (domain === 'server' && serverConnection.direct ? '已连接 · ' + serverConnection.address + ' · 可翻译文本已加载' :
      '本机快照 · ' + new Date(catalog.capturedAt).toLocaleString() + (domain === 'server' ? ' · 玩家投稿' : ' · 可离线编辑'))
    : domain === 'server' ? serverConnection.sourceIndex?.blocked ? '已连接，等待可用目录。'
      : '请回到 F12，点击“刷新网页服务端快照”。' : '尚未导出快照';
  if (catalog.available && review === 'updates') $('sourceInfo').textContent = catalog.updateBasis === 'f12-tracking'
    ? '与插件已记录的原文基准比对。'
    : catalog.updateBasis === 'server-previous-export' ? '与本次连接的上一次服务端目录比对。'
      : domain === 'server' ? '同一连接再次导出服务端目录后即可比对。' : '请在游戏中重新导出 F12 快照，以获得原文变化。';
  $('receipt').textContent = draft && receipt?.id === draft.id ? receipt.detail
    : draft && draft.revision !== state.revision ? '磁盘草稿来自旧快照，请重新核对原文。'
    : draft && (draftMode(draft) !== state.workMode || draft.layer !== state.layer) ? '另一翻译模式或译文层有已保存的草稿。'
    : draft ? serverConnection.direct && domain === 'server'
      ? '草稿已保存 · 等待' + (serverConnection.fika ? '发布给全服' : '保存到游戏')
      : '草稿已保存 · 等待游戏确认' : '';
  let count = catalog.total || 0;
  let pageTotal = catalog.pageTotal ?? count;
  const size = catalog.size || 24;
  if (draftOnly) {
    const queryText = $('search').value.trim().toLowerCase();
    const draftRows = [...state.editRows.values()].filter(row => inApiMode() || (rowInScope(row) &&
      [row.source, row.context, editValue(row)].some(value => (value || '').toLowerCase().includes(queryText))));
    count = pageTotal = draftRows.length;
    state.page = Math.max(1, Math.min(Number(params.get('page')), Math.ceil(count / size)));
    state.rows = draftRows.slice((state.page - 1) * size, state.page * size);
    if (state.focus) state.focus = state.rows.find(isFocused) ?? null;
  }
  state.total = count;
  updateView();
  $('total').textContent = sourceBlocked() && !state.revision ? '等待目录' : count + ' 条';
  const pages = Math.max(1, Math.ceil(pageTotal / size));
  $('page').textContent = state.page + ' / ' + pages;
  $('prev').disabled = state.page === 1;
  $('next').disabled = state.page >= pages;
  $('layerHelp').textContent = inApiMode()
    ? '保存到' + layerNames[state.layer] + '层。跨页队列每次最多发送 30 条。'
    : '精翻保存到人工层。清空可恢复下层译文。';
  $('saveHelp').textContent = domain === 'server'
    ? serverConnection.direct ? serverConnection.fika ? '校对后保存草稿，再确认发布给全服。' : '校对后保存草稿，再选择“保存到游戏”。' :
      '保存后请在游戏中预览并提交给服主审核。'
    : '保存后请在游戏中点击“应用网页 F12 草稿”。';
  renderRows();
}
function run(action) { return Promise.resolve().then(action).catch(error => { if (error.name !== 'AbortError') say(error.message); }); }
function canRefreshInBackground() {
  return !hostStopped && !document.hidden && $('glossaryPanel').hidden && $('cfgPanel').hidden &&
    !state.dirty && !state.busy && !state.saving && !state.picking &&
    !document.activeElement?.matches('input, textarea, select');
}
async function refreshInBackground() {
  if (checkingSync || hostStopped || document.hidden) return;
  checkingSync = true;
  try {
    const connectionChanged = await refreshServerConnection();
    if (serverBlocked()) return;
    if (connectionChanged && state.domain === 'server' && !$('translationWorkspace').hidden &&
        !state.dirty && !state.busy && !state.saving) {
      await load({ restore: true });
      return;
    }
    if (state.domain === 'server' && state.dirty && !draftNeedsCheck && !state.busy && !state.saving) {
      const { revision } = await api('server/status');
      if (revision && state.domain === 'server' && state.dirty && state.revision !== revision) {
        draftNeedsCheck = true;
        updateWorkspaceVisibility();
        updateButtons();
      }
    }
    if (!canRefreshInBackground()) return;
    const domain = state.domain;
    const query = state.query;
    const next = await api(domain + '/status');
    if (domain === state.domain && query === state.query && canRefreshInBackground() &&
        state.syncKey !== syncKey(next.revision, next.draftId, next.receiptId, next.receiptState, next.receiptDetail))
      await load({ restore: true, background: true });
  } catch {
    // Retry while the page stays open. Manual refresh reports errors.
  } finally { checkingSync = false; }
}
function resetEditing({ keepSelection = false } = {}) {
  draftNeedsCheck = false;
  if (!keepSelection) {
    state.selected.clear();
    state.excluded.clear();
  }
  state.edits.clear(); state.editRows.clear(); state.exchange = []; state.focus = null; state.dirty = false;
  state.failedBatch = [];
  state.resultSummary = '';
  state.manualStep = 0;
  $('exchangePrompt').value = $('exchange').value = '';
}
function renderScope(id, caption, options, scope, update) {
  const included = options.filter(option => inScope(scope, option.id));
  const all = $(id + 'All');
  all.checked = options.length > 0 && included.length === options.length;
  all.indeterminate = included.length > 0 && !all.checked;
  all.disabled = options.length === 0 || !!state.busy || state.saving || state.picking;
  all.onchange = () => update(all.checked ? null : new Set());
  $(id + 'Summary').textContent = all.checked ? '全部' + caption : caption + ' ' + included.length + ' / ' + options.length;
  const choices = options.map(option => {
    const label = node('label', 'checkbox');
    const input = node('input');
    input.type = 'checkbox';
    input.checked = inScope(scope, option.id);
    input.disabled = !!state.busy || state.saving || state.picking;
    input.onchange = () => {
      const next = new Set(included.map(item => item.id));
      if (input.checked) next.add(option.id);
      else next.delete(option.id);
      update(next.size === options.length ? null : next);
    };
    label.append(input, node('span', '', option.label));
    return label;
  });
  $(id + 'Choices').replaceChildren(...choices);
}
function renderScopes() {
  renderScope('source', '来源', state.groups.map(group => ({ id: group.id, label: group.name + ' · ' + group.count })),
    sourceScope, next => changeScope('source', next));
  renderScope('field', '字段', state.fields.map(field => ({ id: field, label: fieldName(field) })),
    fieldScope, next => changeScope('field', next));
}
function changeScope(id, next) {
  if (state.busy || state.saving || state.picking) { renderScopes(); return; }
  if (id === 'source') sourceScope = next;
  else fieldScope = next;
  for (const [key, row] of state.selected) if (!rowInScope(row)) state.selected.delete(key);
  if (state.focus && !rowInScope(state.focus)) state.focus = null;
  state.page = 1;
  renderScopes();
  run(load);
}
function updateView() {
  const review = state.view === 'review';
  const apiDraft = inApiMode() && showingDraft();
  const active = $('cfgPanel').hidden && $('glossaryPanel').hidden;
  for (const view of ['f12', 'server', 'review']) $(view + 'Tab').setAttribute('aria-pressed', active && view === state.view);
  $('reviewTools').hidden = !review || apiDraft;
  $('catalogFilters').hidden = $('catalogSearch').hidden = apiDraft;
  $('previewTools').hidden = review || inApiMode();
  $('collapsePlugins').hidden = state.view !== 'f12' || inApiMode();
  $('missingFilter').hidden = review;
  $('reviewDomain').value = state.domain;
  $('title').textContent = apiDraft ? ($('mode').value === 'machine' ? '机翻' : 'API') + '草稿校对' :
    review ? '翻译更新' : captions[state.domain];
  updateWorkspaceVisibility();
}
function switchView(view, domain = view === 'review' ? state.domain : view) {
  document.body.dataset.primaryView = view === 'review' ? 'updates' : 'translate';
  noticeNavigation++;
  if (domain === 'server' && !serverConnection.id) {
    if (view !== 'review') return;
    domain = 'f12';
  }
  if (!$('cfgPanel').hidden) {
    showCfg(false);
    updateView();
  }
  if (!$('glossaryPanel').hidden) {
    showGlossary(false);
    updateView();
  }
  if (state.view === view && state.domain === domain) return;
  if (state.saving || state.picking || (state.domain !== domain && (state.busy || !discardConfirmed()))) {
    $('reviewDomain').value = state.domain;
    return;
  }
  const changedDomain = state.domain !== domain;
  if (changedDomain) {
    releaseApiConsent('workbench', workbenchConsent);
    workbenchConsent = null;
    resetEditing();
    sourceScope = null;
    fieldScope = null;
    collapsedPlugins.clear();
    Object.assign(state, { domain, workMode: 'manual', revision: '', previous: null });
    state.trialDone = false;
    state.layer = currentLayer();
    $('receipt').textContent = '';
  }
  if (view === 'review') {
    $('reviewScope').value = state.edits.size ? 'draft' : 'updates';
  }
  Object.assign(state, { view, page: 1, rows: [], previewRows: [], groups: [], fields: [], focus: null });
  $('search').value = ''; $('missing').checked = false;
  updateView();
  $('sourceInfo').textContent = '正在读取快照…';
  renderRows();
  say('');
  run(() => load({ restore: changedDomain }));
}
async function switchWorkMode(mode, platform = 'ai') {
  if ((state.workMode === mode && (mode === 'manual' || $('mode').value === platform)) ||
      state.busy || state.saving || state.picking || !discardConfirmed()) return;
  if (mode === 'api') {
    const domain = state.domain;
    const consent = await confirmPaidApi('workbench', platform === 'ai'
      ? '同意后可进入本工作区的 API 翻译模块。' : '机翻使用供应商的官方接口，接口可能按量计费。');
    if (!consent) return;
    if (domain !== state.domain || hostStopped) { releaseApiConsent('workbench', consent); return; }
    releaseApiConsent('workbench', workbenchConsent);
    workbenchConsent = consent;
  } else {
    releaseApiConsent('workbench', workbenchConsent);
    workbenchConsent = null;
  }
  const draftVisible = showingDraft();
  resetEditing({ keepSelection: true });
  state.workMode = mode;
  state.guideStep = 0;
  state.trialDone = false;
  if (mode === 'api' && $('mode').value !== platform) {
    state.selected.clear();
    state.failedBatch = [];
    $('mode').value = platform;
    modeChanged();
  }
  $('missing').checked = mode === 'api';
  state.layer = currentLayer();
  if (draftVisible) state.view = state.domain;
  state.page = 1;
  state.rows = [];
  state.previewRows = [];
  updateView();
  renderRows();
  run(() => load({ restore: true }));
}
$('manualMode').onclick = () => switchWorkMode('manual');
$('apiMode').onclick = () => switchWorkMode('api', 'ai');
$('machineMode').onclick = () => switchWorkMode('api', 'machine');
async function toggleApiDraft(open) {
  if (open && inApiMode()) state.guideStep = 3;
  state.view = open ? 'review' : state.domain;
  if (open) $('reviewScope').value = 'draft';
  state.page = 1;
  updateView();
  await load();
}
$('apiDraftView').onclick = () => run(() => toggleApiDraft(!showingDraft()));
$('boardScope').onclick = () => { openGuideStep(0); $('translationWorkspace').scrollIntoView(); };
$('boardDraft').onclick = () => $('apiDraftView').click();
function providerChanged() {
  const provider = selectedProvider();
  $('key').value = '';
  $('appId').value = '';
  $('model').value = provider?.model || '';
  $('json').closest('label').hidden = provider?.supportsJsonObject === false;
  $('jsonPolicy').hidden = provider?.supportsJsonObject !== false;
  $('providerKeyLabel').textContent = provider?.keyRequired ? '翻译平台 API 密钥' : '翻译平台 API 密钥（可选）';
  $('providerKeyHelp').hidden = !provider?.documentation?.startsWith('https://');
  if (!$('providerKeyHelp').hidden) $('providerKeyHelp').href = provider.documentation;
  state.trialDone = false;
  clearModelList('model');
  updateButtons();
}
function platformPreference(mode) {
  try { return JSON.parse(localStorage.getItem('volcano-platform-' + mode)); }
  catch { return null; }
}
function rememberPlatform() {
  try {
    localStorage.setItem('volcano-platform-' + $('mode').value, JSON.stringify({
      provider: $('provider').value, model: $('model').value.trim()
    }));
  } catch { /* The guide also works with storage disabled. */ }
}
function clearModelList(model) {
  $(model + 'List').replaceChildren();
  $(model + 'Status').textContent = '';
}
function setupModelRefresh(model, provider, key) {
  $(key).addEventListener('input', () => clearModelList(model));
  $(model + 'Refresh').onclick = async () => {
    const consent = model === 'cfgModel' ? cfgConsent : workbenchConsent;
    if (!consent) return;
    const selected = $(provider).value;
    const credential = $(key).value;
    const status = $(model + 'Status');
    const button = $(model + 'Refresh');
    button.disabled = true;
    status.textContent = '正在查询…';
    try {
      const { models } = await api('models', { provider: selected, key: credential, consent });
      if ($(provider).value !== selected || $(key).value !== credential) return;
      $(model + 'List').replaceChildren(...models.map(value => option(value, value)));
      status.textContent = '找到 ' + models.length + ' 个模型，可选择或自行输入。';
      $(model).focus();
    } catch (error) {
      if ($(provider).value === selected && $(key).value === credential) status.textContent = error.message;
    } finally { button.disabled = false; }
  };
}
setupModelRefresh('model', 'provider', 'key');
setupModelRefresh('cfgModel', 'cfgProvider', 'cfgKey');
function modeChanged() {
  const mode = $('mode').value;
  const saved = platformPreference(mode);
  const preferred = providers[mode].some(item => item.id === saved?.provider) ? saved.provider : mode === 'ai' ? 'deepseek' : 'microsoft';
  setOptions('provider', providers[mode].map(item => option(item.id, item.name)), preferred);
  $('aiMain').hidden = $('aiOptions').hidden = mode !== 'ai';
  $('machineFields').hidden = mode === 'ai';
  providerChanged();
  if (mode === 'ai' && saved?.provider === $('provider').value && typeof saved.model === 'string' && saved.model.length <= 150)
    $('model').value = saved.model;
  updateButtons();
}
function showStart(visible) {
  if (visible) document.body.dataset.primaryView = 'home';
  if (visible) for (const id of ['tasksPanel', 'collabPanel', 'settingsPanel']) $(id).hidden = true;
  $('startCards').hidden = !visible;
  $('startTab').setAttribute('aria-expanded', String(visible));
  if (visible) window.scrollTo(0, 0);
  try { sessionStorage.setItem('startHidden', visible ? '0' : '1'); } catch {}
}

function updatePrimarySummary() {
  const source = $('sourceInfo')?.textContent?.trim();
  const total = $('total')?.textContent?.trim();
  const queue = $('queueCount')?.textContent?.trim();
  const draft = $('draftCount')?.textContent?.trim();
  const failed = String(state.failedBatch?.length || 0);
  if ($('homeCoverage')) $('homeCoverage').textContent = source && !source.includes('正在读取') ? source : '等待快照';
  if ($('homeMissing')) $('homeMissing').textContent = total || '—';
  if ($('homeChanges')) $('homeChanges').textContent = state.view === 'review' ? (total || '待检查') : '待检查';
  if ($('homeFailures')) $('homeFailures').textContent = failed;
  if ($('tasksQueue')) $('tasksQueue').textContent = queue || '0';
  if ($('tasksDraft')) $('tasksDraft').textContent = draft || String(state.edits?.size || 0);
  if ($('tasksFailed')) $('tasksFailed').textContent = failed;
  if ($('recentTaskList')) {
    const entries = [];
    if (state.busy || state.saving) entries.push('当前翻译任务正在处理');
    if (Number(queue || 0) > 0) entries.push('跨页队列 · ' + queue + ' 条');
    if (Number(draft || 0) > 0) entries.push('当前草稿 · ' + draft + ' 条');
    if (serverConnection.reviewSession) entries.push('服务端投稿审核可用');
    $('recentTaskList').replaceChildren(...(entries.length ? entries : ['暂无正在进行的任务']).map(text => {
      const item = document.createElement('span'); item.textContent = text; return item;
    }));
  }
  if ($('collabServerStatus')) $('collabServerStatus').textContent = serverConnection.direct
    ? '已直连 ' + serverConnection.address
    : serverConnection.id ? '已从游戏读取快照，服务端草稿仍需回到 F12 确认。' : '尚未连接服务端。连接后可按来源批量翻译。';
  if ($('collabReviewStatus')) $('collabReviewStatus').textContent = serverConnection.reviewSession
    ? '存在待审核投稿，可以逐条修改后批准或拒绝。' : '需要服务端审核会话才能查看投稿。';
}

function setPrimaryView(view) {
  const allowed = new Set(['home', 'translate', 'updates', 'tasks', 'resources', 'collab', 'settings']);
  if (!allowed.has(view)) view = 'home';
  document.body.dataset.primaryView = view;
  document.title = ({ home: '首页', translate: '翻译中心', updates: '检查更新', tasks: '任务中心', resources: '语言资源', collab: '协作管理', settings: '设置' }[view] || '汉化工作台') + ' · 汉化工作台';
  for (const button of document.querySelectorAll('.primary-nav button'))
    button.toggleAttribute('aria-current', button.id === view + 'Nav');
  const standalonePanels = { home: 'startCards', tasks: 'tasksPanel', collab: 'collabPanel', settings: 'settingsPanel' };
  for (const [name, id] of Object.entries(standalonePanels)) $(id).hidden = view !== name;
  if (view === 'home') {
    showCfg(false); showGlossary(false); showStart(true);
  } else if (view === 'translate') {
    showCfg(false); showGlossary(false); showStart(false);
    switchView(state.view === 'review' ? 'review' : state.domain === 'server' ? 'server' : 'f12');
  } else if (view === 'updates') {
    showCfg(false); showGlossary(false); showStart(false); switchView('review');
  } else if (view === 'resources') {
    showCfg(false); showStart(false); showGlossary(true);
  } else if (view === 'tasks' || view === 'collab' || view === 'settings') {
    showCfg(false); showGlossary(false); showStart(false);
  }
  updatePrimarySummary();
}

for (const view of ['home', 'translate', 'updates', 'tasks', 'resources', 'collab', 'settings'])
  $(view + 'Nav').onclick = () => setPrimaryView(view);
$('tasksContinue').onclick = () => setPrimaryView('translate');
$('recentTasksOpen').onclick = () => setPrimaryView('tasks');
$('tasksOpenApi').onclick = () => { setPrimaryView('translate'); $('apiMode').click(); };
$('tasksOpenReview').onclick = () => setPrimaryView('updates');
$('tasksOpenServer').onclick = () => { setPrimaryView('translate'); $('serverTab').click(); };
$('collabConnect').onclick = () => $('directServer').click();
$('collabServer').onclick = () => { setPrimaryView('translate'); $('serverTab').click(); };
$('collabReview').onclick = () => $('pendingTab').click();
$('collabSettings').onclick = () => setPrimaryView('settings');
$('settingsF12').onclick = () => setPrimaryView('translate');
$('settingsCfg').onclick = () => { $('cfgTab').click(); document.body.dataset.primaryView = 'settings'; };
$('settingsAppearance').onclick = () => $('settingsTitle').scrollIntoView({ behavior: 'smooth', block: 'start' });
setInterval(updatePrimarySummary, 1000);
$('startHide').onclick = () => showStart(false);
$('startTab').onclick = () => showStart($('startCards').hidden);
$('startSettings').onclick = () => run(async () => {
  if (standalone) { $('cfgTab').click(); showStart(false); return; }
  switchView('f12');
  if (state.domain !== 'f12') return;
  if (!state.revision) await load({ restore: true });
  if (state.domain !== 'f12' || $('startCards').hidden) return;
  if (!state.revision) {
    $('startF12Hint').textContent = '请先在 F12 的网页工作台中刷新快照，然后点击下方“刷新快照与回执”。';
    return;
  }
  showStart(false);
  await switchWorkMode('api');
});
$('startGame').onclick = () => {
  if (!serverConnection.id) {
    if (standalone) $('directServer').click();
    else $('startGameHint').textContent = '未连接游戏。请进入主菜单，在 F12 刷新网页服务端快照。服主可以直接连接。';
    return;
  }
  switchView('server');
  if (state.domain === 'server') showStart(false);
};
$('startAdmin').onclick = () => $(serverConnection.reviewSession ? 'pendingTab' : 'directServer').click();
const standalone = document.querySelector('meta[name=workbench-mode]').content === 'standalone';
if (standalone) {
  $('boardLocal').textContent = '离线 CFG';
  $('startSettings').textContent = '选择离线 CFG 文件';
  $('startF12Hint').textContent = '不启动游戏也能翻译插件配置。选择 CFG，校对后下载译文文件。';
}
try { if (sessionStorage.getItem('startHidden') === '1') showStart(false); } catch {}
if (!document.body.dataset.primaryView) {
  let hidden = false;
  try { hidden = sessionStorage.getItem('startHidden') === '1'; } catch {}
  document.body.dataset.primaryView = 'home';
  if (!hidden) setPrimaryView('home');
}
$('f12Tab').onclick = () => switchView('f12');
$('serverTab').onclick = () => serverConnection.id ? switchView('server') : $('directServer').click();
for (const button of $('toolsMenu').querySelectorAll('button')) button.addEventListener('click', () => { $('toolsMenu').open = false; });
function updateDirectConnect() {
  const needsKey = !!directProbe?.needsKey || directManualKey;
  $('directAddressStep').hidden = needsKey;
  $('directAddressSummary').hidden = !needsKey;
  $('directKeyField').hidden = !needsKey;
  $('directAddressValue').textContent = $('directAddress').value.trim();
  $('directConnect').textContent = needsKey ? '验证并打开翻译' : '检测并连接';
  $('directConnect').disabled = directBusy || !$('directAddress').value.trim() ||
    (needsKey && !$('directKey').value.trim());
}
function resetDirectPrompt() {
  directProbe = null;
  directManualKey = false;
  $('directKey').value = '';
  $('directKeyField').hidden = true;
  $('directManualKey').hidden = true;
  $('directStatus').textContent = '';
  $('directCertificateField').hidden = !directAddressOptions().localHttps;
  updateDirectConnect();
}
function directAddressOptions() {
  const address = $('directAddress').value.trim();
  let localHttps = false;
  try {
    const url = new URL(address);
    localHttps = url.protocol === 'https:' &&
      (url.hostname === 'localhost' || /^127(?:\.\d{1,3}){3}$/.test(url.hostname) || url.hostname === '[::1]');
  } catch {}
  return { address, localHttps, trustLocalCertificate: localHttps && $('directLocalCertificate').checked };
}
$('directServer').onclick = () => {
  $('toolsMenu').open = false;
  $('directDisconnect').hidden = !serverConnection.direct;
  if (serverConnection.direct) $('directAddress').value = serverConnection.address;
  resetDirectPrompt();
  if (serverConnection.direct) $('directStatus').textContent = '已连接 ' + serverConnection.address;
  $('directServerDialog').showModal();
};
$('directServerDialog').addEventListener('close', resetDirectPrompt);
$('directServerDialog').addEventListener('cancel', event => { if (directBusy) event.preventDefault(); });
$('directClose').onclick = () => $('directServerDialog').close();
$('directAddress').oninput = resetDirectPrompt;
$('directLocalCertificate').onchange = resetDirectPrompt;
$('directKey').oninput = updateDirectConnect;
$('directEditAddress').onclick = () => { resetDirectPrompt(); $('directAddress').focus(); };
$('directManualKey').onclick = () => {
  directManualKey = true;
  $('directManualKey').hidden = true;
  $('directStatus').textContent = '';
  updateDirectConnect();
  $('directKey').focus();
};
async function changeDirectConnection(connect) {
  if (directBusy || state.busy || state.saving || (connect && $('directConnect').disabled) || !discardConfirmed()) return;
  const { address, trustLocalCertificate } = directAddressOptions();
  directBusy = true;
  for (const id of ['directConnect', 'directDisconnect', 'directClose', 'directAddress', 'directKey', 'directLocalCertificate', 'directEditAddress', 'directManualKey'])
    $(id).disabled = true;
  try {
    if (connect && !directProbe) {
      $('directStatus').textContent = '正在检测服务端…';
      directProbe = await api('direct/probe', { address, trustLocalCertificate });
      if (directProbe.needsKey) {
        $('directStatus').textContent = directProbe.fika ? '服务端启用了 Fika 或未明确报告联机状态。玩家可直接进游戏使用译文，管理译文需要服务端管理员密钥。'
          : '这是远程服务器。请填写该服务器的管理员密钥，翻译平台的 API 密钥稍后再填。';
        return;
      }
    }
    const adminKey = connect && (directProbe?.needsKey || directManualKey) ? $('directKey').value.trim() : '';
    $('directKey').value = '';
    $('directStatus').textContent = connect ? '正在授权并读取可翻译文本…' : '正在断开…';
    await api(connect ? 'direct/connect' : 'direct/disconnect', connect ? { address, adminKey, trustLocalCertificate } : {});
    resetEditing();
    sourceScope = null;
    fieldScope = null;
    state.previous = null;
    state.revision = '';
    await refreshServerConnection();
    state.layer = currentLayer();
    $('directServerDialog').close();
    if (connect) {
      if (serverConnection.direct) showStart(false);
      if (state.domain === 'server' && state.view === 'server') {
        state.page = 1;
        await load({ restore: true });
      } else switchView('server');
    } else if (state.domain === 'server' && !serverBlocked()) {
      await load({ restore: true });
    }
  } catch (error) {
    $('directManualKey').hidden = !(connect && directProbe && !directProbe.needsKey && !directManualKey);
    $('directStatus').textContent = error.message;
  } finally {
    directBusy = false;
    for (const id of ['directDisconnect', 'directClose', 'directAddress', 'directKey', 'directLocalCertificate', 'directEditAddress', 'directManualKey']) $(id).disabled = false;
    updateDirectConnect();
    if (directProbe?.needsKey || directManualKey) $('directKey').focus();
  }
}
const pending = { session: null, rows: [], receipts: [], index: 0, page: 1, pages: 1, busy: false };
function currentCandidate() { return pending.rows[pending.index]; }
function pendingControls() {
  const blocked = pending.busy || pending.session !== serverConnection.reviewSession;
  const row = currentCandidate();
  $('pendingClose').disabled = pending.busy;
  for (const card of $('reviewBoard').querySelectorAll('button')) card.disabled = blocked;
  $('pendingSelect').disabled = $('pendingRefresh').disabled = blocked;
  $('pendingPrev').disabled = blocked || pending.page <= 1;
  $('pendingNext').disabled = blocked || pending.page >= pending.pages;
  $('pendingReject').disabled = blocked || !row;
  $('pendingText').disabled = blocked || !row || row.stale;
  $('pendingApprove').disabled = blocked || serverConnection.sourceIndex?.blocked || !row || row.stale || !$('pendingText').value.trim();
}
function renderReviewBoard() {
  const columns = [$('readyCards'), $('staleCards'), $('decisionCards')];
  for (const column of columns) column.replaceChildren();
  pending.rows.forEach((row, index) => {
    const card = node('button', 'review-card');
    card.type = 'button';
    card.setAttribute('aria-pressed', String(index === pending.index));
    card.append(node('span', '', row.player || '玩家'), node('strong', '', row.translation.slice(0, 120)),
      node('small', '', row.stale ? '原文或状态已变化 · 仅可拒绝' : row.source.slice(0, 100)));
    card.onclick = () => {
      if (pending.busy || pending.session !== serverConnection.reviewSession || currentCandidate() === row ||
          pending.rows[index] !== row || !discardCandidate()) return;
      pending.index = index;
      renderCandidate();
      $('pendingPanel').scrollIntoView({ block: 'nearest' });
    };
    columns[row.stale ? 1 : 0].append(card);
  });
  for (const result of pending.receipts) {
    const card = node('div', 'review-card');
    card.append(node('strong', '', result.label), node('small', '', result.receipt));
    columns[2].append(card);
  }
  columns.forEach((column, i) => {
    $(['readyCount','staleCount','decisionCount'][i]).textContent = column.childElementCount;
    if (!column.childElementCount) column.append(node('p', 'row-meta',
      pending.busy && i < 2 ? '正在读取…' : ['本页暂无待审投稿','本页暂无过期投稿','本次连接最近 20 条处理结果'][i]));
  });
}
function renderCandidate() {
  renderReviewBoard();
  const row = currentCandidate();
  $('pendingPanel').hidden = !row;
  $('pendingSelect').selectedIndex = pending.index;
  $('pendingMeta').textContent = row ? [row.player, row.id, row.submittedAt].join(' · ') : '';
  $('pendingSource').textContent = row?.source || '';
  $('pendingText').value = row?.translation || '';
  $('pendingWarning').textContent = row?.stale ? '原文或缺译状态已变化，仅可拒绝。' : '';
  pendingControls();
}
function discardCandidate() {
  const row = currentCandidate();
  return !row || $('pendingText').value === row.translation.replace(/\r\n?/g, '\n') || confirm('放弃对这条投稿的修改？');
}
async function readPending(page, receipt = '') {
  if (pending.busy) return;
  const session = pending.session;
  pending.busy = true;
  pending.rows = [];
  renderCandidate();
  $('pendingCount').textContent = '正在读取…';
  $('pendingStatus').textContent = receipt;
  try {
    const result = await api('direct/pending', { reviewSession: session, page });
    if (session !== serverConnection.reviewSession) throw new Error('管理员连接已变化。');
    Object.assign(pending, { rows: result.entries, index: 0, page: result.page, pages: result.pages });
    setOptions('pendingSelect', pending.rows.map(row => option(row.submissionId,
      (row.stale ? '已过期 · ' : '') + (row.player || '玩家') + ' · ' + row.source.slice(0, 62))));
    $('pendingCount').textContent = result.total ? '共 ' + result.total + ' 条 · 第 ' + result.page + ' / ' + result.pages + ' 页' : '暂无待审投稿';
  } catch (error) {
    $('pendingCount').textContent = '列表未更新';
    $('pendingStatus').textContent = receipt + ' ' + error.message;
  } finally {
    pending.busy = false;
    renderCandidate();
  }
}
async function decideCandidate(approve) {
  const row = currentCandidate();
  const session = pending.session;
  const translation = $('pendingText').value;
  if (pending.busy || !row || pending.session !== serverConnection.reviewSession || (approve && (serverConnection.sourceIndex?.blocked || row.stale || !translation.trim()))) return;
  const question = approve ? (serverConnection.fika ? '批准并发布给全服' : '批准并保存到游戏') : '拒绝这条投稿';
  if (!confirm(question + '？\n' + serverConnection.address + '\n' + row.id + (approve ? '\n' + translation.slice(0, 180) : ''))) return;
  pending.busy = true;
  pendingControls();
  $('pendingStatus').textContent = '正在等待服务端回执…';
  let receipt;
  try {
    const result = await api('direct/decision', { reviewSession: pending.session, submissionId: row.submissionId, approve, translation: approve ? translation : '' });
    receipt = (approve ? '已批准并保存' : '已拒绝') + ' · 回执 ' + result.submissionId;
    if (result.restartRequired) receipt += ' · 部分内容需重启服务端。';
    else if (result.liveApplied) receipt += ' · 已在服务端生效。';
    if (result.refreshRequired) receipt += ' 请刷新可翻译文本。';
    if (session !== serverConnection.reviewSession || session !== pending.session) {
      $('pendingDialog').close();
      return;
    }
    pending.receipts.unshift({ label: (approve ? '已批准 · ' : '已拒绝 · ') + (row.player || '玩家'), receipt });
    pending.receipts.length = Math.min(pending.receipts.length, 20);
  } catch (error) {
    $('pendingStatus').textContent = error.message + ' 请刷新列表核对处理结果。';
    return;
  } finally { pending.busy = false; pendingControls(); }
  await readPending(pending.page, receipt);
  if (approve && state.domain === 'server' && !state.dirty && !state.busy && !state.saving)
    await run(() => load({ restore: true }));
}
$('pendingTab').onclick = () => {
  if (!serverConnection.reviewSession || state.busy || state.saving || pending.busy) return;
  if (state.dirty) { say('请先保存当前草稿，再审核投稿。'); return; }
  pending.session = serverConnection.reviewSession;
  $('pendingDestination').textContent = (serverConnection.fika ? '全服发布 · ' : '管理员 · ') + serverConnection.address;
  $('pendingDialog').showModal();
  readPending(1);
};
$('pendingSelect').onchange = () => {
  if (!discardCandidate()) { $('pendingSelect').selectedIndex = pending.index; return; }
  pending.index = $('pendingSelect').selectedIndex;
  renderCandidate();
};
$('pendingText').oninput = pendingControls;
$('pendingPrev').onclick = () => discardCandidate() && readPending(pending.page - 1);
$('pendingNext').onclick = () => discardCandidate() && readPending(pending.page + 1);
$('pendingRefresh').onclick = () => discardCandidate() && readPending(pending.page);
$('pendingApprove').onclick = () => decideCandidate(true);
$('pendingReject').onclick = () => decideCandidate(false);
$('pendingClose').onclick = () => { if (!pending.busy && discardCandidate()) $('pendingDialog').close(); };
$('pendingDialog').oncancel = event => { if (pending.busy || !discardCandidate()) event.preventDefault(); };
$('pendingDialog').onclose = () => {
  pending.session = null;
  pending.rows = [];
  $('pendingSelect').replaceChildren();
  renderCandidate();
};
$('directConnect').onclick = () => changeDirectConnection(true);
$('directDisconnect').onclick = () => changeDirectConnection(false);
$('reviewTab').onclick = () => switchView('review');
$('reviewDomain').onchange = () => switchView('review', $('reviewDomain').value);
$('reviewScope').onchange = () => { state.page = 1; run(load); };
$('previewLanguage').onchange = () => renderRows();
$('clearSearch').onclick = () => { $('search').value = ''; state.page = 1; run(load); };
$('collapsePlugins').onclick = () => {
  const groups = [...new Set(state.previewRows.map(row => row.group))];
  const collapse = groups.some(group => !collapsedPlugins.has(group));
  for (const group of groups) if (collapse) collapsedPlugins.add(group); else collapsedPlugins.delete(group);
  $('collapsePlugins').textContent = collapse ? '展开本页' : '全部折叠';
  renderRows();
};
$('editorText').oninput = () => {
  if (!state.focus) return;
  patch(state.focus, $('editorText').value);
  updateEffective();
  renderRows({ editor: false });
};
$('reload').onclick = () => run(async () => {
  await refreshServerConnection();
  if (serverBlocked()) return;
  if (state.busy || state.saving || state.picking || indexRequest) return;
  if (state.domain === 'server' && serverConnection.direct) {
    await api('direct/refresh', {});
    await refreshServerConnection();
    if (serverConnection.sourceIndex?.blocked) return;
  }
  if (!discardConfirmed()) return;
  resetEditing({ keepSelection: true });
  await load({ restore: true });
});
$('shutdown').onclick = () => run(async () => {
  if (state.saving || state.busy || !discardConfirmed()) return;
  if (glossary.loading || (glossary.dirty && !window.confirm('词表有未保存修改。仍要停止本地网页服务？'))) return;
  await api('shutdown', {});
  hostStopped = true;
  state.dirty = false;
  glossary.dirty = false;
  say('本地服务已退出。可关闭此页，或从 F12 重新打开。');
  $('shutdown').disabled = true;
});
$('missing').onchange = () => { state.page = 1; run(load); };
let searchTimer;
$('search').oninput = () => { clearTimeout(searchTimer); searchTimer = setTimeout(() => { state.page = 1; run(load); }, 220); };
$('prev').onclick = () => { state.page--; run(load); };
$('next').onclick = () => { state.page++; run(load); };
$('provider').onchange = () => { providerChanged(); rememberPlatform(); };
$('model').addEventListener('change', () => { state.trialDone = false; rememberPlatform(); updateButtons(); });
$('pageSelect').onchange = () => {
  for (const row of state.rows) selectRow(row, $('pageSelect').checked);
  renderRows();
};
$('clear').onclick = () => { state.selected.clear(); state.excluded.clear(); renderRows(); };
$('selectMatching').onclick = () => run(async () => {
  if (!inApiMode() || showingDraft() || state.busy || state.saving || state.picking) return;
  const domain = state.domain;
  const revision = state.revision;
  const params = catalogParams();
  const filter = params.toString();
  params.set('selection', 'matching');
  params.set('mode', $('mode').value);
  params.set('revision', revision);
  state.picking = true;
  updateButtons();
  try {
    const { rows } = await api(domain + '/catalog?' + params);
    if (state.domain !== domain || state.revision !== revision || !inApiMode() || catalogParams().toString() !== filter) return;
    state.selected.clear();
    $('guidePreview').open = false;
    for (const row of rows) if (!state.excluded.has(keyOf(row))) state.selected.set(keyOf(row), row);
    renderRows();
    say('已跨页选中 ' + state.selected.size + ' 条。可取消勾选单条，每次最多翻译 30 条。');
  } finally { state.picking = false; updateButtons(); }
});
async function prepareQueueBatch(maxItems = 30, preferred = null, prune = true) {
  const limit = Math.min(maxItems, draftLimit() - state.edits.size);
  const revision = state.revision;
  const domain = state.domain;
  const edits = (preferred ? preferred.map(key => state.selected.get(key)).filter(Boolean) : [...state.selected.values()]).slice(0, limit);
  if (limit <= 0 || !edits.length) return [];
  state.picking = true;
  updateButtons();
  try {
    const { rows } = await api(domain + '/selection-resolve', { revision, edits });
    if (revision !== state.revision || domain !== state.domain || !inApiMode()) return [];
    const present = new Set(rows.filter(row => row.source.length <= 30000).map(keyOf));
    const dropped = edits.filter(row => !present.has(keyOf(row)));
    for (const row of prune ? dropped : []) {
      state.selected.delete(keyOf(row));
      state.excluded.add(keyOf(row));
    }
    let characters = 0;
    const batch = [];
    for (const row of rows) {
      if (!present.has(keyOf(row))) continue;
      if (characters + row.source.length > 30000) break;
      characters += row.source.length;
      batch.push(row);
    }
    if (prune && dropped.length) {
      renderRows();
      say('已移除 ' + dropped.length + ' 条已变化或超过长度上限的原文。');
    }
    return batch;
  } finally { state.picking = false; updateButtons(); }
}
$('manualSave').onclick = $('save').onclick = () => run(async () => {
  const domain = state.domain;
  const previous = state.previous;
  if (previous && !window.confirm('保存后会替换此工作区的上一份磁盘草稿。继续？')) return;
  const sent = [...state.edits.values()];
  state.saving = true;
  updateButtons();
  try {
    const result = await api(domain + '/stage', { revision: state.revision, previous, layer: state.layer, workMode: state.workMode, edits: sent });
    if (state.domain !== domain) return;
    state.previous = result.id;
    state.dirty = JSON.stringify(sent) !== JSON.stringify([...state.edits.values()]);
    if (!inApiMode()) state.manualStep = 2;
    state.resultSummary = `草稿已保存 · ${result.count} 条`;
    say('已保存 ' + result.count + ' 条草稿。' +
      (domain === 'server' && serverConnection.direct
        ? serverConnection.fika ? '可继续发布给全服。' : '可继续保存到游戏。' : '请到游戏确认。'));
    await load();
  } finally { state.saving = false; updateButtons(); }
});
$('directPublish').onclick = () => run(async () => {
  if ($('directPublish').disabled || !serverConnection.direct) return;
  const destination = serverConnection.address;
  const action = serverConnection.fika ? '发布给全服' : '保存到游戏';
  if (!window.confirm('确认' + action + '？\n目标服务器：' + destination +
      (serverConnection.fika ? '\n保存后，全服会使用更新后的正式译文。部分文本需重启服务端。' : ''))) return;
  state.saving = true;
  updateButtons();
  try {
    const result = await api('direct/publish', { id: state.previous, revision: state.revision });
    resetEditing({ keepSelection: true });
    state.manualStep = 2;
    state.guideStep = 3;
    state.resultSummary = `服务端已保存 ${result.count} 条`;
    let status = result.detail;
    try {
      await api('direct/refresh', {});
      await refreshServerConnection();
      await load({ restore: true });
    } catch (error) {
      status += ' 可翻译文本刷新未完成，可点击“刷新可翻译文本”重试。' + error.message;
    }
    say(status);
  } finally { state.saving = false; updateButtons(); }
});
$('guidePreview').ontoggle = () => run(async () => {
  if (!$('guidePreview').open || state.busy || state.saving || state.picking) return;
  $('guidePreviewText').textContent = '正在核对原文…';
  const rows = await prepareQueueBatch(5, null, false);
  $('guidePreviewText').textContent = rows.length ? rows.map(row => row.source).join('\n\n') : '当前没有可试译的条目。';
});
async function translateBatch(maxItems, preferred = null) {
  if (!inApiMode() || state.busy || state.saving || state.picking || $('translate').disabled) return;
  const mode = $('mode').value;
  const provider = selectedProvider();
  const credentials = [$('key').value, $('model').value, $('appId').value];
  const selected = await prepareQueueBatch(maxItems, preferred);
  if (!selected.length) return;
  const editsBefore = new Map(state.edits);
  const revision = state.revision;
  const domain = state.domain;
  if (!provider || provider !== selectedProvider() || providerIssue(provider) ||
      credentials.some((value, index) => value !== $(['key', 'model', 'appId'][index]).value)) return;
  const description = '将 ' + selected.length + ' 条原文发送给 ' + provider.name + '，可能计费。';
  if (!workbenchConsent || (mode !== 'ai' && !window.confirm(description + '继续？'))) return;
  if (state.busy || sourceBlocked() || revision !== state.revision || domain !== state.domain || !inApiMode() || mode !== $('mode').value) return;
  const body = { revision, edits: selected.map(({ id, group, stamp }) => ({ id, group, stamp })), mode, provider: provider.id, consent: workbenchConsent };
  for (const id of ['key', 'model', 'reasoning', 'prompt', 'appId', 'region', 'sourceLanguage']) body[id] = $(id).value;
  for (const id of ['timeout', 'batch', 'input', 'output', 'requests', 'tokens', 'delay']) body[id] = $(id).valueAsNumber;
  body.json = $('json').checked;
  const controller = new AbortController();
  state.busy = controller;
  state.busyMode = mode;
  updateButtons();
  say('正在等待供应商响应…');
  try {
    const result = await api(domain + '/translate', body, controller.signal);
    if (revision !== state.revision) { say('快照已变化，已跳过本次结果。'); return; }
    const applicable = result.values.filter(row => editsBefore.get(keyOf(row)) === state.edits.get(keyOf(row)));
    const byKey = new Map(selected.map(row => [keyOf(row), row]));
    for (const row of applicable) {
      patch(byKey.get(keyOf(row)), row.text);
      state.selected.delete(keyOf(row));
      state.excluded.add(keyOf(row));
    }
    // Move rejected items to the back so other pending pages can still progress.
    for (const row of selected) {
      const k = keyOf(row);
      const pending = state.selected.get(k);
      if (pending) {
        state.selected.delete(k);
        state.selected.set(k, pending);
      }
    }
    state.trialDone = state.trialDone || maxItems === 5;
    state.failedBatch = selected.filter(row => state.selected.has(keyOf(row))).map(keyOf);
    state.resultSummary = `${applicable.length} 条已处理 · ${state.failedBatch.length} 条待处理`;
    state.guideStep = 3;
    if (applicable.length) await toggleApiDraft(true);
    else renderRows();
    const reasons = (result.reasons || []).map(({ reason, count }) => '\n' + count + ' 条 · ' + reason).join('');
    say('已回填 ' + applicable.length + ' 条，队列剩余 ' + state.selected.size + ' 条。' +
      (result.failed ? ' 本批 ' + result.failed + ' 条未取得有效译文。' : '') +
      (result.reused ? ` 复用本地检查点 ${result.reused} 条。` : '') +
      (applicable.length !== result.values.length ? ' 已保留任务期间手工改动的条目。' : '') +
      (result.stopped ? ' 任务在完成前停止。' : '') + reasons);
  } finally { state.busy = null; state.busyMode = null; updateButtons(); }
}
$('trial').onclick = () => run(() => translateBatch(5));
$('translate').onclick = () => run(() => translateBatch(30));
$('retryBatch').onclick = () => run(() => translateBatch(30, state.failedBatch));
$('cancel').onclick = () => {
  if (state.busy) { state.busy.abort(); say('已取消等待。供应商可能已处理已送达的请求。'); }
};
$('promptBtn').onclick = () => run(async () => {
  if (!inApiMode() || $('promptBtn').disabled) return;
  const rows = await prepareQueueBatch();
  if (!rows.length) return;
  const revision = state.revision, domain = state.domain;
  const edits = rows.map(({ group, id, stamp }) => ({ group, id, stamp }));
  const result = await api(domain + '/exchange', { revision, edits });
  if (revision !== state.revision || domain !== state.domain || !inApiMode()) return;
  state.exchange = rows;
  updateButtons();
  $('exchangePrompt').value = result.prompt;
  $('exchangePrompt').focus();
  $('exchangePrompt').select();
});
$('import').onclick = () => run(async () => {
  const rows = state.exchange, revision = state.revision, domain = state.domain;
  if (!rows.length || !inApiMode()) throw new Error('请先生成本批提示词。');
  const edits = rows.map(({ group, id, stamp }) => ({ group, id, stamp }));
  const before = new Map(state.edits);
  const input = await api(domain + '/exchange', { revision, edits, reply: $('exchange').value });
  if (rows !== state.exchange || revision !== state.revision || domain !== state.domain || !inApiMode()) return;
  const map = new Map(state.exchange.map((row, i) => ['t' + (i + 1), row]));
  const staged = Object.entries(input).map(([key, text]) => {
    const row = map.get(key);
    if (!row || typeof text !== 'string' || !text.trim() || text.length > 4000) throw new Error('回填含未知标识或无效译文。');
    if (before.get(keyOf(row)) !== state.edits.get(keyOf(row))) throw new Error('草稿已变化，请核对后再回填。');
    return { ...row, text };
  });
  for (const row of staged) {
    patch(row, row.text);
    state.selected.delete(keyOf(row));
    state.excluded.add(keyOf(row));
  }
  if (staged.length) await toggleApiDraft(true);
  say('已回填 ' + staged.length + ' 条。保存草稿时会校验占位符等格式。');
});
const glossary = { doc: null, revision: null, example: '', dirty: false, loading: false, page: 1 };
function glossarySay(message) { $('glossaryStatus').textContent = message; }
function glossaryAction(action) {
  return Promise.resolve().then(action).catch(error => glossarySay(error.message));
}
function showGlossary(visible) {
  if (visible) noticeNavigation++;
  if (visible) { showCfg(false); showStart(false); for (const id of ['tasksPanel', 'collabPanel', 'settingsPanel']) $(id).hidden = true; window.scrollTo(0, 0); }
  if (visible) document.body.dataset.primaryView = 'resources';
  $('glossaryPanel').hidden = !visible;
  updateWorkspaceVisibility();
  $('glossaryTab').setAttribute('aria-pressed', visible);
  if (visible) for (const view of ['f12', 'server', 'review']) $(view + 'Tab').setAttribute('aria-pressed', 'false');
}
async function loadGlossary() {
  if (glossary.loading || (glossary.dirty && !window.confirm('重新读取将替换未保存的术语。继续？'))) return;
  glossary.loading = true;
  renderGlossary();
  try {
    const data = await api('glossary');
    glossary.example = data.example;
    glossary.revision = data.revision ?? null;
    const schema = window.GlossaryTools;
    glossary.doc = schema.parse(data.error ? '' : data.text);
    glossary.dirty = false;
    glossary.page = 1;
    glossarySay(data.error ? '现有词表无法解析，可导入修复后的 TSV。保存前会备份原文件。' : '');
  } finally {
    glossary.loading = false;
    renderGlossary();
  }
}
function renderGlossary() {
  const doc = glossary.doc;
  for (const id of ['glossaryAdd', 'glossaryPreset', 'glossaryExport', 'glossarySave', 'glossaryCheck',
    'glossaryEnabled', 'glossaryChars', 'glossaryLimit', 'glossaryImport'])
    $(id).disabled = !doc || glossary.loading;
  $('glossaryReload').disabled = glossary.loading;
  if (!doc) return;
  $('glossaryEnabled').checked = doc.enabled;
  $('glossaryChars').value = doc.maxcharacters;
  $('glossaryLimit').value = doc.maxentries;
  const query = $('glossarySearch').value.trim().toLowerCase();
  const filtered = doc.rows.filter(row => [row.source, row.target].some(value => value.toLowerCase().includes(query)));
  const size = 16;
  const pages = Math.max(1, Math.ceil(filtered.length / size));
  glossary.page = Math.max(1, Math.min(glossary.page, pages));
  $('glossaryPage').textContent = glossary.page + ' / ' + pages + ' · ' + filtered.length + ' 条';
  $('glossaryPrev').disabled = glossary.page <= 1 || glossary.loading;
  $('glossaryNext').disabled = glossary.page >= pages || glossary.loading;
  const rows = $('glossaryRows'); rows.replaceChildren();
  if (!filtered.length) {
    const tr = node('tr');
    const empty = node('td', 'empty-state', query ? '没有匹配的术语，请更换搜索词。' :
      '暂无术语。新增一条常用译名，或导入已有的 TSV 词表。');
    empty.colSpan = 4;
    tr.append(empty);
    rows.append(tr);
  }
  for (const entry of filtered.slice((glossary.page - 1) * size, glossary.page * size)) {
    const tr = node('tr');
    const enabled = node('input');
    enabled.type = 'checkbox'; enabled.checked = entry.enabled;
    enabled.setAttribute('aria-label', '启用术语');
    enabled.onchange = () => { entry.enabled = enabled.checked; markGlossary(); };
    const remove = node('button', '', '删除');
    remove.onclick = () => {
      doc.rows.splice(doc.rows.indexOf(entry), 1);
      markGlossary(); renderGlossary();
    };
    const controls = [enabled];
    for (const [field, limit, label] of [['source', 80, '术语原文'], ['target', 120, '指定译名']]) {
      const input = node('input');
      input.maxLength = limit; input.value = entry[field];
      input.setAttribute('aria-label', label);
      input.oninput = () => { entry[field] = input.value; markGlossary(); };
      controls.push(input);
    }
    for (const control of [...controls, remove]) {
      control.disabled = glossary.loading;
      const td = node('td'); td.append(control); tr.append(td);
    }
    rows.append(tr);
  }
}
function markGlossary() {
  glossary.dirty = true;
  $('glossaryHits').textContent = '';
  glossarySay('术语表有未保存修改。');
}
$('glossaryTab').onclick = () => {
  showGlossary(true);
  if (!glossary.doc) glossaryAction(loadGlossary);
};
$('glossaryReload').onclick = () => glossaryAction(loadGlossary);
$('glossarySearch').oninput = () => { glossary.page = 1; renderGlossary(); };
$('glossaryPrev').onclick = () => { glossary.page--; renderGlossary(); };
$('glossaryNext').onclick = () => { glossary.page++; renderGlossary(); };
$('glossaryEnabled').onchange = () => { glossary.doc.enabled = $('glossaryEnabled').checked; markGlossary(); };
$('glossaryChars').oninput = () => { glossary.doc.maxcharacters = $('glossaryChars').value; markGlossary(); };
$('glossaryLimit').oninput = () => { glossary.doc.maxentries = $('glossaryLimit').value; markGlossary(); };
$('glossaryAdd').onclick = () => {
  glossary.doc.rows.unshift({ enabled: true, source: '', target: '' });
  $('glossarySearch').value = ''; glossary.page = 1; markGlossary(); renderGlossary();
  $('glossaryRows').querySelector('input[aria-label="术语原文"]')?.focus();
};
$('glossaryPreset').onclick = () => glossaryAction(() => {
  if (!glossary.example) throw new Error('未找到示例术语表。');
  if (glossary.doc.rows.length && !window.confirm('用示例替换当前编辑的词表？')) return;
  glossary.doc = window.GlossaryTools.parse(glossary.example);
  glossary.page = 1; markGlossary(); renderGlossary();
});
$('glossaryImport').onchange = () => glossaryAction(async () => {
  const input = $('glossaryImport');
  try {
    const file = input.files[0];
    if (!file) return;
    if (file.size > 262144) throw new Error('术语表超过 256 KiB。');
    if (glossary.doc.rows.length && !window.confirm('载入 TSV 将替换当前编辑的词表。继续？')) return;
    glossary.doc = window.GlossaryTools.parse(await file.text());
    glossary.page = 1; markGlossary(); renderGlossary();
  } finally { input.value = ''; }
});
$('glossaryExport').onclick = () => glossaryAction(() => {
  const data = window.GlossaryTools.serialize(glossary.doc);
  const link = node('a');
  const url = URL.createObjectURL(new Blob([data], { type: 'text/tab-separated-values;charset=utf-8' }));
  link.href = url; link.download = 'eft.zh-CN.tsv';
  document.body.append(link); link.click(); link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
});
$('glossarySave').onclick = () => glossaryAction(async () => {
  const text = window.GlossaryTools.serialize(glossary.doc);
  glossary.loading = true; renderGlossary();
  try {
    const saved = await api('glossary', { text, revision: glossary.revision });
    glossary.revision = saved.revision; glossary.dirty = false;
    glossarySay('已保存。接下来执行网页 AI 翻译时会采用这份词表。');
  } finally { glossary.loading = false; renderGlossary(); }
});
$('glossaryCheck').onclick = () => glossaryAction(() => {
  $('glossaryHits').textContent = window.GlossaryTools.preview(glossary.doc, $('glossaryProbe').value, 12000) || '无命中术语。';
});
function showCfg(visible) {
  if (visible) noticeNavigation++;
  if (visible) { showGlossary(false); showStart(false); for (const id of ['tasksPanel', 'collabPanel', 'settingsPanel']) $(id).hidden = true; window.scrollTo(0, 0); }
  if (visible) document.body.dataset.primaryView = 'settings';
  else {
    releaseApiConsent('cfg', cfgConsent);
    cfgConsent = null;
  }
  $('cfgPanel').hidden = !visible;
  $('cfgTab').setAttribute('aria-pressed', visible);
  if (visible) {
    for (const tab of ['f12Tab', 'serverTab', 'reviewTab', 'glossaryTab']) $(tab).setAttribute('aria-pressed', 'false');
    renderCfg();
  }
  updateWorkspaceVisibility();
}
function cfgScope() {
  const query = $('cfgSearch').value.trim().toLowerCase();
  return (cfg.plan?.items || []).filter(row => !query ||
    [row.id, row.source, row.section, cfg.values.get(row.id)].some(text => text?.toLowerCase().includes(query)));
}
function renderCfg() {
  const pageSize = 15;
  const rows = cfgScope();
  $('cfgDetected').textContent = cfg.plan?.items.length ?? 0;
  $('cfgDone').textContent = cfg.values.size;
  $('cfgFailed').textContent = cfg.failures.size;
  const pages = Math.max(1, Math.ceil(rows.length / pageSize));
  cfg.page = Math.min(Math.max(1, cfg.page), pages);
  $('cfgRows').replaceChildren(...rows.slice((cfg.page - 1) * pageSize, cfg.page * pageSize).map(row => {
    const tr = node('tr');
    tr.append(node('td', '', fieldName(row.field) + (row.section ? ' · ' + row.section : '')),
      node('td', '', row.source), node('td', '', cfg.values.get(row.id) || cfg.failures.get(row.id) || (row.manualOnly ? row.eligibility : '待翻译')));
    return tr;
  }));
  $('cfgTable').hidden = $('cfgPages').hidden = !cfg.plan;
  document.querySelector('#cfgPanel .cfg-filters').hidden = !cfg.plan;
  $('cfgPage').textContent = rows.length + ' 个字段 · ' + cfg.page + ' / ' + pages + ' 页';
  $('cfgPrev').disabled = cfg.page === 1;
  $('cfgNext').disabled = cfg.page >= pages;
  const locked = Boolean(cfg.busy) || cfg.reading;
  const ready = cfg.plan && $('cfgGuid').value.trim() === cfg.plan.guid;
  $('cfgApiControls').hidden = !cfgConsent;
  $('cfgEnableApi').hidden = Boolean(cfgConsent);
  $('cfgFile').disabled = $('cfgGuid').disabled = locked;
  $('cfgRead').disabled = !cfg.input || locked;
  $('cfgTranslate').disabled = locked || !cfgConsent || aiPaused || aiStopPending || !ready || !rows.some(row => !row.manualOnly && !cfg.values.has(row.id)) || !providers.ai.length;
  $('cfgDownload').disabled = locked || !ready || cfg.values.size === 0;
  $('cfgCancel').disabled = !cfg.busy;
  if (cfg.plan) $('cfgSource').textContent = cfg.input.file + ' · ' + cfg.plan.name + ' · 已译 ' +
    cfg.values.size + ' / ' + cfg.plan.items.length + ' 个静态字段' +
    (cfg.plan.skippedTypes ? ' · ' + cfg.plan.skippedTypes + ' 组候选值由 F12 确认' : '');
}
function cfgSay(text) { $('cfgStatus').textContent = text; }
function cfgAction(action) {
  return Promise.resolve().then(action).catch(error => {
    cfgSay(error.name === 'AbortError' ? '已取消等待。供应商可能已处理已经发出的请求。' : error.message);
  });
}
async function cfgRead(input, guid) {
  if (cfg.busy || cfg.reading || (cfg.dirty && !window.confirm('重新读取将丢弃本页尚未下载的译文。继续？'))) return;
  cfg.reading = true;
  renderCfg();
  try {
    const plan = await api('cfg/preview', { ...input, guid });
    Object.assign(cfg, { plan, input: { ...input, guid: plan.guid }, values: new Map(), failures: new Map(), page: 1, dirty: false });
    $('cfgGuid').value = plan.guid;
    $('cfgSearch').value = '';
    cfgSay('请核对插件 GUID，按需筛选要试译的字段。');
  } finally { cfg.reading = false; renderCfg(); }
}
function cfgProviderChanged() {
  const provider = providers.ai.find(item => item.id === $('cfgProvider').value);
  $('cfgKey').value = '';
  $('cfgModel').value = provider?.model || '';
  clearModelList('cfgModel');
}
$('cfgTab').onclick = () => showCfg(true);
$('cfgEnableApi').onclick = () => cfgAction(async () => {
  const consent = await confirmPaidApi('cfg', '同意后可在离线 CFG 中启用 API 翻译。');
  if (!consent) return;
  if ($('cfgPanel').hidden || hostStopped) { releaseApiConsent('cfg', consent); return; }
  cfgConsent = consent;
  renderCfg();
});
$('cfgProvider').onchange = cfgProviderChanged;
$('cfgGuid').oninput = renderCfg;
$('cfgSearch').oninput = () => { cfg.page = 1; renderCfg(); };
$('cfgPrev').onclick = () => { cfg.page--; renderCfg(); };
$('cfgNext').onclick = () => { cfg.page++; renderCfg(); };
$('cfgFile').onchange = () => cfgAction(async () => {
  const input = $('cfgFile');
  const file = input.files[0];
  try {
    if (!file) return;
    if (file.size > 262144) throw new Error('CFG 文件超过 256 KiB。');
    let text;
    try { text = new TextDecoder('utf-8', { fatal: true }).decode(await file.arrayBuffer()); }
    catch { throw new Error('CFG 需要使用 UTF-8 编码。'); }
    await cfgRead({ file: file.name, cfg: text }, '');
  } finally { input.value = ''; }
});
$('cfgRead').onclick = () => cfgAction(() => cfgRead(cfg.input, $('cfgGuid').value.trim()));
$('cfgCancel').onclick = () => cfg.busy?.abort();
$('cfgTranslate').onclick = () => cfgAction(async () => {
  if ($('cfgTranslate').disabled) return;
  const max = $('cfgCount').valueAsNumber;
  if (!Number.isInteger(max) || max < 1 || max > 120) throw new Error('本次字段数须为 1 至 120。');
  const rows = cfgScope().filter(row => !row.manualOnly && !cfg.values.has(row.id));
  const ids = [...rows.filter(row => !cfg.failures.has(row.id)), ...rows.filter(row => cfg.failures.has(row.id))]
    .slice(0, max).map(row => row.id);
  const provider = providers.ai.find(item => item.id === $('cfgProvider').value);
  if (!provider || !ids.length || !cfgConsent) return;
  const controller = new AbortController();
  cfg.busy = controller;
  renderCfg();
  cfgSay('正在翻译本次字段…');
  try {
    const result = await api('cfg/translate', { ...cfg.input, ids, provider: provider.id, key: $('cfgKey').value, consent: cfgConsent,
      model: $('cfgModel').value, reasoning: 'off', batch: 12 }, controller.signal);
    for (const [id, reason] of Object.entries(result.failures)) cfg.failures.set(id, reason);
    const received = Object.entries(result.values);
    for (const [id, text] of received) {
      cfg.values.set(id, text);
      cfg.failures.delete(id);
    }
    if (received.length) cfg.dirty = true;
    cfgSay('本次完成 ' + received.length + ' 条，累计完成 ' + cfg.values.size + ' 条。' +
      (result.reused ? ` 复用本地检查点 ${result.reused} 条。` : '') +
      (Object.keys(result.failures).length ? ' 失败原因可在列表查看。' : '') + (result.stopped ? ' 已达到本次任务限制。' : ''));
  } finally { cfg.busy = null; renderCfg(); }
});
$('cfgDownload').onclick = () => cfgAction(async () => {
  if ($('cfgDownload').disabled) return;
  cfg.reading = true;
  renderCfg();
  try {
    const result = await api('cfg/export', { ...cfg.input, values: Object.fromEntries(cfg.values) });
    const link = node('a');
    const url = URL.createObjectURL(new Blob([result.text], { type: 'application/json;charset=utf-8' }));
    link.href = url;
    link.download = result.name;
    document.body.append(link); link.click(); link.remove();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
    cfg.dirty = false;
    cfgSay('已导出 ' + result.name + '。请先检查内容。');
  } finally { cfg.reading = false; renderCfg(); }
});
window.addEventListener('beforeunload', event => {
  if (state.dirty || glossary.dirty || state.busy || state.saving || cfg.dirty || cfg.busy) { event.preventDefault(); event.returnValue = ''; }
});
run(async () => {
  $('shutdown').hidden = document.querySelector('meta[name=workbench-launch]').content !== 'desktop';
  openBrowserLease();
  renewBrowserTab();
  aiPaused = (await api('ai-stop')).paused;
  showAiStop();
  window.setInterval(renewBrowserTab, 15000);
  window.setInterval(refreshInBackground, 5000);
  document.addEventListener('visibilitychange', () => {
    if (!document.hidden) renewBrowserTab();
    else stopIndexCheck();
    refreshInBackground();
  });
  providers = await api('providers');
  setOptions('cfgProvider', providers.ai.map(item => option(item.id, item.name)));
  cfgProviderChanged();
  modeChanged();
  updateView();
  await refreshServerConnection();
  await load({ restore: true });
  if (standalone && !serverConnection.id) showStart(true);
});
