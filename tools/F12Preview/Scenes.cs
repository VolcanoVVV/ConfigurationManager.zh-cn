using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace ConfigurationManagerZhCn;

internal static partial class TranslationPanel
{
    static string Folder;
    static int number;
    static void Page(string name,int tab=0,int step=0,int width=420,int height=816,Action draw=null)
    {
        _selectedTab=tab;
        _apiGuideStep=_guideStep=step;
        _drawerRect=new Rect(0,0,width,height);
        _splitForLayout=width>=TranslationDrawerLayout.SplitWidth;
        _overviewForLayout=ShowTranslationOverview(_overviewRequested,_domain,tab,_startForLayout,_appearanceForLayout);
        SyncSidePreview();
        var tree=PreviewGUILayout.Record(draw??(()=>DrawDrawerWindow(0)));
        Render.Save(Path.Combine(Folder,(++number).ToString("00")+"-"+name+".png"),tree,width,height);
    }

    static void Guide(string name,int tab,int count)
    {
        for(int i=0;i<count;i++) Page(name+"-"+(i+1),tab,i);
    }

    // Invoke only local navigation handlers. No saving, publishing or API requests.
    static void CheckNavigation()
    {
        void Check(string button, Func<bool> result)
        {
            PreviewGUILayout.Click=button;
            PreviewGUILayout.Record(()=>DrawDrawerWindow(0));
            if(PreviewGUILayout.Click!=null || !result())throw new Exception("Navigation failed: "+button);
        }
        _domain=WorkbenchDomain.F12Settings;
        _methodForLayout=_playerForLayout=_sourceBlockedForLayout=_pickerRequested=_pickerConfirm=false;
        _drawerRect=new Rect(0,0,420,816);
        _overviewForLayout=true;
        _selectedTab=0;
        Check("开始编辑 ›",()=>_requestedGuideStep==1 && !_overviewRequested);
        Check("AI 批量",()=>_clientDestination==1 && _requestedApiGuideStep==0);
        _overviewForLayout=false;
        _selectedTab=1;
        _apiGuideStep=0;
        Check("设置翻译平台",()=>_requestedApiGuideStep==1);
        _apiGuideStep=1;
        Check("‹ 上一步",()=>_requestedApiGuideStep==0);
        _scroll=new Vector2(0,85);
        Check("更多 ▾",()=>_compactToolsOpen);
        _toolsForLayout=true;
        Check("返回工作台",()=>!_compactToolsOpen && _scroll.y==85);
        _toolsForLayout=false;
        _selectedTab=0;
        _guideStep=_requestedGuideStep=1;
        _manualValue="未保存";
        Check("‹ 上一步",()=>_pickerConfirm && _pendingEditorNavigation!=null && _requestedGuideStep==1);
        Console.WriteLine("PASS: 7 offline navigation checks");
    }

    public static void Main(string[] args)
    {
        Folder=args[0];
        Directory.CreateDirectory(Folder);
        var fixture=Path.Combine(AppContext.BaseDirectory,"fixture");
        Directory.CreateDirectory(fixture);
        Directory.CreateDirectory(Path.Combine(fixture,"zh-cn"));
        File.Copy(args[1],Path.Combine(fixture,"zh-cn","UI.json"),true);
        typeof(Paths).GetProperty("PluginPath").SetValue(null,fixture);
        typeof(Paths).GetProperty("GameRootPath").SetValue(null,fixture);
        _plugin=(ConfigurationManagerZhCnPlugin)RuntimeHelpers.GetUninitializedObject(typeof(ConfigurationManagerZhCnPlugin));
        _plugin.BindSettings(new ConfigFile(Path.Combine(fixture,"sample.cfg"),false){SaveOnConfigSet=false});
        TranslationPanelTheme.Ensure(new PreviewGUISkin(),_plugin.Appearance);
        PreviewGUI.skin=TranslationPanelTheme.Skin;
        _serverCanDiscoverForLayout=true;
        _pageProgress=1;
        _startForLayout=true;
        Page("首次使用");
        foreach(var name in new[]{"Terkoiz.Freecam","Dynamic Maps","Example – Custom Difficulty and Gameplay Settings","Volcano Subtitle"})
        {
            var snap=new LocalizationSnapshot{ Guid="demo."+_snapshots.Count,PluginName=name,PluginVersion="1.4.9" };
            foreach(var key in new[]{"Movement speed","Enable free camera","Toggle camera","Zoom sensitivity"})
                snap.Settings.Add(new SettingSnapshot{Category="Camera",StorageKey=key,DispName=key,Description="Adjust the movement speed of the camera while holding Shift.",ValueType="Single"});
            _snapshots.Add(snap);
            Inventories[snap.Guid]=new TranslationInventory{Total=43,Translated=36,Protected=18,HasFiles=true,Manual=32,Ai=4};
        }
        var first=_snapshots[0];
        _selectedPluginGuid=first.Guid;
        BatchSelection.Add(first.Guid);
        _editorItems=first.CreateWorkItems();
        _batchPlan.Targets.Add(new TranslationBatchTarget{Guid=first.Guid,Name=first.PluginName,Items=_editorItems.Take(7).ToList()});
        _batchPlan.SelectedPlugins=1;
        _pendingAiCount=7;
        _batchItemCount=43;
        _editorIndex=2;
        _manualLoaded=true;
        _manualValue=_manualOriginalValue="移动速度";
        _manualDraftItem=_editorItems[2];
        _changes.Add(new TranslationChange{Id=_manualDraftItem.Id,Current=_manualDraftItem,State="已修改",OldSource="Speed",NewSource="Movement speed",Context="设置名称"});
        Page("首页");
        Page("首页宽屏",width:1024);
        _startForLayout=false;
        Page("翻译");
        Page("翻译窄屏",width:320,height:600);
        _aiApiKey="fixture";
        Page("批量概览",1);
        _toolsForLayout=true;
        Page("更多");
        _overviewRequested=false;
        typeof(WebWorkbenchBridge).GetField("_openForLayout",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,true);
        Page("快照与草稿");
        _toolsForLayout=false;
        Guide("人工",0,3);
        _manualValue="镜头移动速度";
        Page("编辑宽屏",0,1,1060);
        _manualValue=_manualOriginalValue;
        _exchangeOpenForLayout=true;
        Page("离线回填",0,0,320);
        _exchangeOpenForLayout=false;
        _aiApiKey="fixture";
        Guide("AI",1,4);
        _aiAdvanced=true;
        Page("高级设置",1,1,320,720);
        _aiAdvanced=false;
        _machineApiKey="fixture";
        Guide("机器翻译",2,4);
        _machineWeb=true;
        _webPendingItem=_editorItems[2];
        Guide("网页回填",2,4);
        _machineWeb=false;
        Page("显示范围",3);
        Page("更新无基准",4);
        _hasBaseline=true;
        Page("更新有变化",4);
        _appearanceForLayout=true;
        Page("外观");
        _customForLayout=true;
        Page("自定义颜色",width:1000);
        _appearanceForLayout=false;
        _jobRunningForLayout=_paidForLayout=_statusDetailsForLayout=true;
        _status="正在翻译 · Terkoiz.Freecam";
        _progressCompleted=7;_progressTotal=24;_progressStarted=DateTime.UtcNow.AddSeconds(-15);
        Page("运行中",1,3,320,520);
        _jobRunningForLayout=_paidForLayout=_statusDetailsForLayout=false;
        _status="就绪";
        _pendingApiTab=1;_paidNoticeUntil=5;
        Page("付费确认",width:420,height:310,draw:()=>DrawPaidNotice(0));
        _pendingApiTab=null;
        _pickerRequested=true;
        SyncPluginPickerLayout();
        Page("插件选择",width:620,height:640,draw:()=>DrawPluginPickerWindow(0));
        _pickerBatch=true;
        PickerDraft.Add(first.Guid);
        Page("批量选择",width:620,height:640,draw:()=>DrawPluginPickerWindow(0));
        _pickerConfirmForLayout=true;
        Page("草稿确认",width:420,height:480,draw:()=>DrawPluginPickerWindow(0));
        GlossaryEditorWindow.Show();
        GlossaryEditorWindow.SyncLayout();
        Page("术语表",width:880,height:730,draw:()=>GlossaryEditorWindow.DrawContents(0));
        GlossaryEditorWindow.Suspend();
        _pickerRequested=_pickerVisible=_pickerConfirmForLayout=false;
        _domain=WorkbenchDomain.ServerGameText;
        var caps=new ServerTranslationCapabilities{ServerVersion="1.14",ProtocolVersion=2,FikaDetected=true,WriteAuthRequired=true};
        caps.Features.UnionWith(new[]{"admin-access","manual-exchange","live-sync","contribution-review","catalog","review-catalog","hot-reload","ai-task-options"});
        caps.Domains.UnionWith(new[]{"item","quest","trader"});
        typeof(ServerTranslationFeature).GetField("_capabilities",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,caps);
        _serverCapabilitiesForLayout=caps;_serverAvailableForLayout=true;
        _serverLockedForLayout=true;
        Page("只读");
        caps.Features.UnionWith(new[]{"pull-sync","contribution-receipts","fika-player-submissions","job-history"});
        _readOnlyPlayerForLayout=true;
        Page("投稿关闭");
        _serverAdminFormForLayout=true;
        Page("只读服主验证",width:340,height:650);
        _serverAdminFormForLayout=_readOnlyPlayerForLayout=false;
        _serverLockedForLayout=false;
        Page("管理员验证");
        _serverSnapshotForLayout=new ServerWorkbenchSnapshot{Revision="demo"};
        foreach(var group in new[]{"基础物品","示例任务包","商人"})
        {
            _serverSnapshotForLayout.SourceGroups.Add(new ServerWorkbenchSourceGroup{Id=group,Name=group,EntryCount=1});
            _serverSnapshotForLayout.EntryCountsBySource[group]=1;
            ServerSourceSelection.Add(group);
            _serverSnapshotForLayout.Entries.Add(new ServerWorkbenchEntry{SourceGroup=group,SourceGroupName=group,Id="sample."+group,Domain="item",English="Field repair kit",Chinese=""});
        }
        _serverSnapshotForLayout.Files.Add(new ServerWorkbenchFile{Path="items.jsonc",Kind="manual",EntryCount=43,Enabled=true});
        _serverProvider=new ServerProviderState{AiName="DeepSeek",AiConfigured=true,MachineName="Microsoft Translator",MachineConfigured=true};
        _pendingPageForLayout=new ServerContributionPage();
        _methodForLayout=_playerForLayout=true;
        Page("玩家入口",2);
        _methodForLayout=false;
        Guide("人工投稿",2,3);
        Guide("玩家AI",0,4);
        Guide("玩家机翻",1,4);
        _playerForLayout=false;_serverAdminForLayout=true;
        caps.FikaDetected=false;
        _localSoloForLayout=true;
        Page("本机服务端翻译",0,1);
        _localSoloForLayout=false;
        caps.FikaDetected=true;
        _serverConnectionForLayout=_serverAdminFormForLayout=true;
        Page("管理授权");
        _serverConnectionForLayout=_serverAdminFormForLayout=false;
        Guide("服主人工",0,3);
        Guide("服主AI",1,4);
        Guide("服主机翻",2,4);
        _pendingPageForLayout.Total=1;
        _pendingPageForLayout.Entries.Add(new ServerContributionEntry{Id="demo.1",SubmissionId="submission.1",Player="Player",Source="Field repair kit",Translation="野战维修包",Mode="manual"});
        _serverReviewPage.Entries.Add(new ServerReviewEntry{Id="demo.1",Domain="item",Source="Field repair kit",Translation="野战维修包",Mode="manual"});
        Page("译文校对",3);
        Page("文件基准",4);
        _serverConnectionForLayout=true;
        Page("服务端其他操作",4,width:1040);
        _serverPublishForLayout=new ServerPublishConfirmation{Destination="本机测试服", Details="发布已安装的服务端译文。"};
        Page("全服确认",width:420,height:320,draw:()=>DrawServerPublishConfirmation(0));
        _serverConnectionForLayout=false;
        _reviewPublishedForLayout=true;
        Page("已有译文",3,width:1000,height:980);
        caps.Features.UnionWith(new[]{"client-api-key","provider-catalog","contribution-receipts","pull-sync","job-history"});
        _serverProvider.Profiles=new JArray();
        _serverProvider.MachineProfiles=new JArray();
        _serverProvider.AiSettings=new JObject{["provider"]="DeepSeek",["model"]="deepseek-flash",["endpoint"]="https://example.invalid/v1"};
        _serverProvider.MachineSettings=new JObject{["provider"]="Microsoft Translator",["endpoint"]="https://example.invalid/translate"};
        _serverAiApiKey=_serverMachineApiKey="fixture";
        Page("服务端AI平台",1,1,height:1400);
        Page("服务端机翻平台",2,1,height:1000);
        Page("服务端试译",1,2);
        _serverAdminForLayout=false;_playerForLayout=true;
        _serverConnectionForLayout=true;
        Page("玩家服务端操作",2);
        _serverConnectionForLayout=false;
        _playerDraftForLayout=new PlayerDraft{Pack=new TranslationExchange{Revision="demo",PlayerOnly=true}};
        foreach(var entry in _serverSnapshotForLayout.Entries)
        {
            _playerDraftForLayout.Pack.Server.Add(entry);
            _playerDraftForLayout.Values[entry.Id]="野战维修包";
        }
        Page("投稿候选",0,3);
        _playerDraftForLayout.Submitted=true;
        Page("投稿回执",0,3);
        _playerForLayout=false;_domain=WorkbenchDomain.F12Settings;
        _pluginIndex=2;
        _editorItems=_snapshots[2].CreateWorkItems();
        _manualValue="按住 Shift 可加快镜头移动速度。松开按键后，镜头将恢复正常移动速度。此设置仅影响自由镜头模式，不会改变角色的行走或奔跑速度。";
        Page("长标题与草稿",0,1,320,640);
        _pluginIndex=0;_editorItems=first.CreateWorkItems();_manualValue=_manualOriginalValue;
        _guideFieldsForLayout=true;
        Page("批量翻译字段",1);
        _plugin.AiStopped.Value=true;
        Page("暂停后恢复",1,2);
        _plugin.AiStopped.Value=false;
        _indexMessageForLayout="正在读取来源索引";
        _indexProgressForLayout=.4f;
        _domain=WorkbenchDomain.ServerGameText;_playerForLayout=true;
        _sourceBlockedForLayout=true;_methodForLayout=true;
        Page("索引进度",2);
        _plugin.Appearance.ToolbarExpanded.Value=true;
        Page("原版工具栏",width:650,height:94,draw:DrawEmbeddedToolbar);
        _plugin.Appearance.ToolbarExpanded.Value=false;
        Page("收起工具栏",width:650,height:94,draw:DrawEmbeddedToolbar);
        Page("Better菜单",width:280,height:162,draw:DrawBetterMenuButtons);
        GlossaryEditorWindow.Show();
        GlossaryEditorWindow.SyncLayout();
        void GlossaryField(string name,object value) =>
            typeof(GlossaryEditorWindow).GetField(name,BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,value);
        GlossaryField("_rawMode",true);
        GlossaryField("_raw","Field repair kit\t野战维修包\nInvalid entry");
        GlossaryField("_status","读取失败，第二行缺少译文。");
        Page("术语表源文件",width:880,height:730,draw:()=>GlossaryEditorWindow.DrawContents(0));
        GlossaryField("_dirty",true);
        GlossaryEditorWindow.RequestClose();
        GlossaryEditorWindow.SyncLayout();
        GlossaryField("_status","");
        Page("术语表关闭确认",width:880,height:730,draw:()=>GlossaryEditorWindow.DrawContents(0));
        GlossaryEditorWindow.Suspend();
        CheckNavigation();
        File.WriteAllLines(Path.Combine(Folder,"layout.txt"),Render.Report);
        Render.Sheets(Folder,number);
        Console.WriteLine("Rendered "+number+" pages in "+Folder);
    }
}
