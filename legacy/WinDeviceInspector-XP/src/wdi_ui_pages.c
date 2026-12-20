#include "wdi_ui.h"
#include "wdi_report.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <shellapi.h>

static void lv_clear_all(HWND lv) {
    ListView_DeleteAllItems(lv);
    HWND hdr = ListView_GetHeader(lv);
    int n = hdr ? Header_GetItemCount(hdr) : 0;
    for (int i = n - 1; i >= 0; i--) ListView_DeleteColumn(lv, i);
}

static void lv_add_col_align(WdiApp *app, HWND lv, int idx, const wchar_t *text, int width96, int fmt) {
    LVCOLUMNW col; memset(&col, 0, sizeof(col));
    col.mask = LVCF_TEXT | LVCF_WIDTH | LVCF_SUBITEM | LVCF_FMT;
    col.fmt = fmt;
    col.pszText = (LPWSTR)text;
    col.cx = wdi_s(app, width96);
    col.iSubItem = idx;
    ListView_InsertColumn(lv, idx, &col);
}

static void lv_add_col(WdiApp *app, HWND lv, int idx, const wchar_t *text, int width96) {
    lv_add_col_align(app, lv, idx, text, width96, LVCFMT_LEFT);
}

static int lv_add_row_param(HWND lv, int row, int img_idx, const wchar_t *c0, LPARAM lparam) {
    LVITEMW it; memset(&it, 0, sizeof(it));
    it.mask = LVIF_TEXT | LVIF_PARAM | (img_idx >= 0 ? LVIF_IMAGE : 0);
    it.iItem = row;
    it.iSubItem = 0;
    it.pszText = (LPWSTR)(c0 ? c0 : L"");
    it.iImage = img_idx;
    it.lParam = lparam;
    return ListView_InsertItem(lv, &it);
}

static int lv_add_row(HWND lv, int row, int img_idx, const wchar_t *c0) {
    return lv_add_row_param(lv, row, img_idx, c0, 0);
}

static void lv_set_cell(HWND lv, int row, int col, const wchar_t *text) {
    ListView_SetItemText(lv, row, col, (LPWSTR)(text ? text : L""));
}

static void lv_get_cell(HWND lv, int row, int col, wchar_t *out, int cap) {
    out[0] = L'\0';
    ListView_GetItemText(lv, row, col, out, cap);
}

void wdi_pages_clear_cards(WdiApp *app) {
    for (int i = 0; i < app->card_count; i++) {
        if (app->cards[i].hwnd && IsWindow(app->cards[i].hwnd))
            DestroyWindow(app->cards[i].hwnd);
        app->cards[i].hwnd = NULL;
    }
    app->card_count = 0;
}

static void add_card_dot(WdiApp *app, int page_id, int idx, int selected, int has_dot, COLORREF dot_color, const wchar_t *l1, const wchar_t *l2) {
    if (app->card_count >= WDI_MAX_CARDS) return;
    int slot = app->card_count;
    HWND hw = CreateWindowExW(0, L"WdiCard", l1,
                              WS_CHILD | WS_VISIBLE | WS_TABSTOP,
                              0, 0, wdi_s(app, 200), app->card_h, app->hwnd_main,
                              (HMENU)(INT_PTR)(IDC_CARD_BASE + slot), app->hinst, NULL);
    SetWindowLongPtrW(hw, GWLP_USERDATA, (LONG_PTR)app);
    WdiCardItem *c = &app->cards[slot];
    c->hwnd = hw;
    c->page_id = page_id;
    c->index = idx;
    c->is_selected = selected;
    c->has_dot = has_dot;
    c->dot_color = dot_color;
    wdi_wcopy(c->line1, 128, l1);
    wdi_wcopy(c->line2, 128, l2);
    app->card_count++;
}

static void add_card(WdiApp *app, int page_id, int idx, int selected, const wchar_t *l1, const wchar_t *l2) {
    add_card_dot(app, page_id, idx, selected, 0, 0, l1, l2);
}

void wdi_pages_hide_all(WdiApp *app) {
    wdi_pages_clear_cards(app);
    HWND controls[] = {
        app->hwnd_list1, app->hwnd_list2, app->hwnd_search, app->hwnd_btn_clear,
        app->hwnd_detail, app->hwnd_detail_wrap, app->hwnd_chk_opt1, app->hwnd_chk_opt2,
        app->hwnd_btn_act[0], app->hwnd_btn_act[1], app->hwnd_btn_act[2],
        app->hwnd_btn_act[3], app->hwnd_btn_act[4], app->hwnd_btn_act[5],
        app->hwnd_set_panel
    };
    for (size_t i = 0; i < sizeof(controls) / sizeof(controls[0]); i++) {
        if (controls[i]) ShowWindow(controls[i], SW_HIDE);
    }
    for (int i = 0; i < WDI_CHAPTER_COUNT; i++) {
        if (app->hwnd_ch_chk[i]) ShowWindow(app->hwnd_ch_chk[i], SW_HIDE);
    }
}

static void show_ctl(HWND h, const wchar_t *text) {
    if (!h) return;
    if (text) SetWindowTextW(h, text);
    ShowWindow(h, SW_SHOW);
}

/* ---------------- Populate Page Data ---------------- */
static void fill_overview(WdiApp *app) {
    int en = app->settings.ui_lang_en;
    ListView_SetImageList(app->hwnd_list1, app->icons.iml16, LVSIL_SMALL);
    lv_clear_all(app->hwnd_list1);
    lv_add_col(app, app->hwnd_list1, 0, wdi_ui_t(app, L"项目", L"Field"), 210);
    lv_add_col(app, app->hwnd_list1, 1, wdi_ui_t(app, L"描述 / 检测值", L"Value"), 600);
    show_ctl(app->hwnd_list1, NULL);

    if (!app->has_snap) {
        int r = lv_add_row(app->hwnd_list1, 0, WDI_ICO_SUMMARY, wdi_ui_t(app, L"状态", L"Status"));
        lv_set_cell(app->hwnd_list1, r, 1, wdi_ui_t(app, L"尚未执行设备扫描 — 请点击工具栏「全面扫描」或「专项扫描」", L"Not scanned yet — click Full Scan or Targeted Scan on toolbar."));
        return;
    }

    const WdiSnapshot *s = &app->snap;
    wchar_t v[512];
    int r = 0;

    /* Clean OS display string (avoid nested parens like "(Build ..., x64 (64-bit))") */
    wchar_t os_disp[160], arch_disp[32];
    wdi_wcopy(os_disp, 160, s->basic.os_product);
    wchar_t *reg_tag = wcsstr(os_disp, L" (Registry:");
    if (reg_tag) *reg_tag = L'\0';
    wdi_wcopy(arch_disp, 32, s->basic.os_arch);
    wchar_t *ap = wcschr(arch_disp, L'(');
    if (ap) { while (ap > arch_disp && *(ap - 1) == L' ') ap--; *ap = L'\0'; }
    _snwprintf(v, 512, L"%s \x00B7 %s (Build %lu.%lu, %s)", s->basic.computer_name, os_disp,
               (unsigned long)s->basic.os_build, (unsigned long)s->basic.os_ubr, arch_disp);
    r = lv_add_row(app->hwnd_list1, r, WDI_ICO_COMPUTER, wdi_ui_t(app, L"主机与操作系统", L"Host & OS"));
    lv_set_cell(app->hwnd_list1, r++, 1, v);

    _snwprintf(v, 512, L"%s (%luT, ~%lu MHz)", s->basic.cpu_name,
               (unsigned long)s->basic.cpu_logical_cores, (unsigned long)s->basic.cpu_mhz);
    r = lv_add_row(app->hwnd_list1, r, WDI_ICO_CPU, wdi_ui_t(app, L"处理器 (CPU)", L"Processor (CPU)"));
    lv_set_cell(app->hwnd_list1, r++, 1, v);

    if (s->gpu_count > 0) {
        size_t pick = 0;
        for (size_t gi = 0; gi < s->gpu_count; gi++) {
            if (!s->gpus[gi].is_virtual) { pick = gi; break; }
        }
        wchar_t vb[48] = L"";
        if (s->gpus[pick].vram_bytes) wdi_fmt_bytes(s->gpus[pick].vram_bytes, vb, 48);
        _snwprintf(v, 512, L"%s%s%s (%u %s)", s->gpus[pick].name,
                   vb[0] ? L" \x00B7 " : L"", vb, (unsigned)s->gpu_count,
                   en ? (s->gpu_count == 1 ? L"adapter" : L"adapters") : L"个显示适配器");
    } else wdi_wcopy(v, 512, L"-");
    r = lv_add_row(app->hwnd_list1, r, WDI_ICO_GPU, wdi_ui_t(app, L"图形处理器 (GPU)", L"Graphics (GPU)"));
    lv_set_cell(app->hwnd_list1, r++, 1, v);

    wchar_t rt[48]; wdi_fmt_bytes(s->basic.ram_total_bytes, rt, 48);
    _snwprintf(v, 512, L"%s (%u %s, %lu%% %s)", rt, (unsigned)s->dimm_count,
               s->dimm_count == 1 ? L"DIMM" : L"DIMMs",
               (unsigned long)s->basic.mem_load_percent, en ? L"used" : L"已用");
    r = lv_add_row(app->hwnd_list1, r, WDI_ICO_MEMORY, wdi_ui_t(app, L"内存 (RAM)", L"Memory (RAM)"));
    lv_set_cell(app->hwnd_list1, r++, 1, v);

    _snwprintf(v, 512, L"%s %s \x00B7 BIOS %s (%s)", s->basic.mobo_vendor, s->basic.mobo_product,
               s->basic.bios_version, s->basic.firmware_mode);
    r = lv_add_row(app->hwnd_list1, r, WDI_ICO_DEVICES, wdi_ui_t(app, L"主板与 BIOS", L"Motherboard & BIOS"));
    lv_set_cell(app->hwnd_list1, r++, 1, v);

    _snwprintf(v, 512, en ? L"%u disk(s) \x00B7 %u volume(s)" : L"%u 块物理磁盘 \x00B7 %u 个卷",
               (unsigned)s->disk_count, (unsigned)s->vol_count);
    r = lv_add_row(app->hwnd_list1, r, WDI_ICO_DISK, wdi_ui_t(app, L"存储设备", L"Storage"));
    lv_set_cell(app->hwnd_list1, r++, 1, v);

    _snwprintf(v, 512, en ? L"%u display(s) \x00B7 %u audio item(s)" : L"%u 台已连接显示器 \x00B7 %u 个音频设备/端点",
               (unsigned)s->display_count, (unsigned)s->audio_count);
    r = lv_add_row(app->hwnd_list1, r, WDI_ICO_DISPLAY, wdi_ui_t(app, L"显示器 / 音频", L"Display / Audio"));
    lv_set_cell(app->hwnd_list1, r++, 1, v);

    unsigned nic_phys = 0, nic_virt = 0;
    for (size_t ni = 0; ni < s->adapter_count; ni++) {
        if (s->adapters[ni].is_virtual_or_filter) nic_virt++;
        else nic_phys++;
    }
    _snwprintf(v, 512, en ? L"%u physical, %u virtual/filter \x00B7 %u TCP/UDP entries"
                          : L"%u 张物理网卡（另 %u 个虚拟/筛选接口）\x00B7 %u 条连接/端口",
               nic_phys, nic_virt, (unsigned)s->conn_count);
    r = lv_add_row(app->hwnd_list1, r, WDI_ICO_NET, wdi_ui_t(app, L"网络与连接", L"Network & Links"));
    lv_set_cell(app->hwnd_list1, r++, 1, v);

    const wchar_t *uac_txt = s->uac_enabled == 1 ? (en ? L"On" : L"已启用") : (s->uac_enabled == 0 ? (en ? L"Off" : L"已关闭") : (en ? L"Unsupported" : L"不支持"));
    const wchar_t *hvci_txt = s->hvci_state == 1 ? (en ? L"On" : L"已开启") : (s->hvci_state == 0 ? (en ? L"Off" : L"未开启") : (en ? L"Unavailable" : L"不可用"));
    _snwprintf(v, 512, en ? L"Power: %s \x00B7 Battery: %s \x00B7 UAC: %s \x00B7 HVCI: %s"
                          : L"供电: %s \x00B7 电池: %s \x00B7 UAC: %s \x00B7 内核隔离(HVCI): %s",
               s->power_ac_dc[0] ? s->power_ac_dc : L"-",
               s->battery_presence[0] ? s->battery_presence : L"-",
               uac_txt, hvci_txt);
    r = lv_add_row(app->hwnd_list1, r, WDI_ICO_HEALTH, wdi_ui_t(app, L"电源 / 安全", L"Power / Security"));
    lv_set_cell(app->hwnd_list1, r++, 1, v);

    _snwprintf(v, 512, en ? L"%u runtimes/tools \x00B7 %u health/startup items" : L"已检出 %u 项运行库与工具 \x00B7 %u 项启动/服务记录",
               (unsigned)s->runtime_count, (unsigned)s->health_count);
    r = lv_add_row(app->hwnd_list1, r, WDI_ICO_RUNTIME, wdi_ui_t(app, L"运行库与工具链", L"Runtimes & Toolchains"));
    lv_set_cell(app->hwnd_list1, r++, 1, v);

    _snwprintf(v, 512, en ? L"Minidump: %d (%s) \x00B7 WER: %d (%s) \x00B7 Events: %u"
                          : L"蓝屏转储: %d (%s) \x00B7 应用崩溃(WER): %d (%s) \x00B7 事件: %u 条",
               s->minidump_count, wdi_status_name(s->minidump_status, en),
               s->wer_count, wdi_status_name(s->wer_status, en), (unsigned)s->event_count);
    r = lv_add_row(app->hwnd_list1, r, WDI_ICO_WARNING, wdi_ui_t(app, L"错误事件与蓝屏转储", L"Events & Crash Dumps"));
    lv_set_cell(app->hwnd_list1, r, 1, v);
}

static void fill_runtimes(WdiApp *app) {
    /* Never call SetWindowTextW(hwnd_search) here — prevents EN_CHANGE infinite recursion! */
    show_ctl(app->hwnd_search, NULL);
    show_ctl(app->hwnd_btn_clear, wdi_ui_t(app, L"清除", L"Clear"));
    show_ctl(app->hwnd_list1, NULL);
    ListView_SetImageList(app->hwnd_list1, NULL, LVSIL_SMALL);
    lv_clear_all(app->hwnd_list1);
    lv_add_col(app, app->hwnd_list1, 0, wdi_ui_t(app, L"分类", L"Category"), 110);
    lv_add_col(app, app->hwnd_list1, 1, wdi_ui_t(app, L"名称", L"Name"), 240);
    lv_add_col(app, app->hwnd_list1, 2, wdi_ui_t(app, L"版本", L"Version"), 120);
    lv_add_col(app, app->hwnd_list1, 3, wdi_ui_t(app, L"架构", L"Arch"), 60);
    lv_add_col(app, app->hwnd_list1, 4, wdi_ui_t(app, L"安装/参考日期", L"Date"), 120);
    lv_add_col(app, app->hwnd_list1, 5, wdi_ui_t(app, L"日期来源", L"DateSource"), 135);
    lv_add_col(app, app->hwnd_list1, 6, wdi_ui_t(app, L"路径", L"Location"), 180);

    int row = 0;
    for (size_t i = 0; i < app->snap.runtime_count; i++) {
        const WdiRuntimeItem *it = &app->snap.runtimes[i];
        if (app->search_text[0] &&
            !wdi_wcontains_ci(it->name, app->search_text) &&
            !wdi_wcontains_ci(it->category, app->search_text) &&
            !wdi_wcontains_ci(it->version, app->search_text)) continue;
        int r = lv_add_row(app->hwnd_list1, row++, -1, it->category);
        lv_set_cell(app->hwnd_list1, r, 1, it->name);
        lv_set_cell(app->hwnd_list1, r, 2, it->version);
        lv_set_cell(app->hwnd_list1, r, 3, it->arch);
        lv_set_cell(app->hwnd_list1, r, 4, it->date_text);
        lv_set_cell(app->hwnd_list1, r, 5, it->date_source);
        lv_set_cell(app->hwnd_list1, r, 6, it->location);
    }
}

static void fill_diagnostics(WdiApp *app) {
    int en = app->settings.ui_lang_en;
    for (int i = 0; i < WDI_CHAPTER_COUNT; i++) {
        wchar_t lbl[96];
        _snwprintf(lbl, 96, L"%02d %s", i + 1, en ? app->snap.modules[i].name_en : app->snap.modules[i].name_zh);
        show_ctl(app->hwnd_ch_chk[i], lbl);
    }
    show_ctl(app->hwnd_btn_act[0], wdi_ui_t(app, L"全选", L"Select All"));
    show_ctl(app->hwnd_btn_act[1], wdi_ui_t(app, L"清空", L"Clear All"));
    show_ctl(app->hwnd_btn_act[2], wdi_ui_t(app, L"启动所选专项扫描", L"Run Targeted Scan"));
    show_ctl(app->hwnd_list1, NULL);
    show_ctl(app->hwnd_detail_wrap, NULL);

    ListView_SetImageList(app->hwnd_list1, NULL, LVSIL_SMALL);
    lv_clear_all(app->hwnd_list1);
    lv_add_col(app, app->hwnd_list1, 0, wdi_ui_t(app, L"章", L"Ch"), 44);
    lv_add_col(app, app->hwnd_list1, 1, wdi_ui_t(app, L"模块名称", L"Module"), 200);
    lv_add_col(app, app->hwnd_list1, 2, wdi_ui_t(app, L"状态", L"Status"), 96);
    lv_add_col_align(app, app->hwnd_list1, 3, wdi_ui_t(app, L"耗时 (ms)", L"Ms"), 78, LVCFMT_RIGHT);
    lv_add_col(app, app->hwnd_list1, 4, wdi_ui_t(app, L"数据来源", L"Source"), 340);

    for (int i = 0; i < WDI_CHAPTER_COUNT; i++) {
        const WdiModuleResult *m = &app->snap.modules[i];
        wchar_t chb[16], msb[24];
        _snwprintf(chb, 16, L"%02d", m->chapter);
        _snwprintf(msb, 24, L"%lu", (unsigned long)m->duration_ms);
        int r = lv_add_row(app->hwnd_list1, i, -1, chb);
        lv_set_cell(app->hwnd_list1, r, 1, en ? m->name_en : m->name_zh);
        lv_set_cell(app->hwnd_list1, r, 2, wdi_status_name(m->status, en));
        lv_set_cell(app->hwnd_list1, r, 3, msb);
        lv_set_cell(app->hwnd_list1, r, 4, m->source);
    }

    WdiStrBuf eb; wdi_sb_init(&eb);
    if (app->snap.error_count == 0) {
        wdi_sb_append(&eb, wdi_ui_t(app, L"暂无采集错误记录。勾选上方模块后点击「启动所选专项扫描」即可单独执行。", L"No collection errors. Check modules above and click Run Targeted Scan."));
    } else {
        for (size_t i = 0; i < app->snap.error_count; i++) {
            wdi_sb_appendf(&eb, L"[%s] (%s): %s\r\n", app->snap.errors[i].code, app->snap.errors[i].source, app->snap.errors[i].message);
        }
    }
    wdi_ui_set_detail_text(app, wdi_sb_cstr(&eb));
    wdi_sb_free(&eb);
}

static void fill_events(WdiApp *app) {
    show_ctl(app->hwnd_search, NULL);
    show_ctl(app->hwnd_btn_clear, wdi_ui_t(app, L"清除", L"Clear"));
    show_ctl(app->hwnd_list1, NULL);
    show_ctl(app->hwnd_detail_wrap, NULL);
    ListView_SetImageList(app->hwnd_list1, NULL, LVSIL_SMALL);
    lv_clear_all(app->hwnd_list1);
    lv_add_col(app, app->hwnd_list1, 0, wdi_ui_t(app, L"主题", L"Topic"), 100);
    lv_add_col(app, app->hwnd_list1, 1, wdi_ui_t(app, L"时间", L"Time"), 135);
    lv_add_col(app, app->hwnd_list1, 2, wdi_ui_t(app, L"级别", L"Level"), 75);
    lv_add_col_align(app, app->hwnd_list1, 3, L"EventID", 68, LVCFMT_RIGHT);
    lv_add_col(app, app->hwnd_list1, 4, wdi_ui_t(app, L"来源", L"Provider"), 155);
    lv_add_col(app, app->hwnd_list1, 5, wdi_ui_t(app, L"摘要（双击弹窗展开）", L"Summary (dbl-click to expand)"), 320);

    int row = 0;
    for (size_t i = 0; i < app->snap.event_count; i++) {
        const WdiEventItem *e = &app->snap.events[i];
        if (app->search_text[0] &&
            !wdi_wcontains_ci(e->topic, app->search_text) &&
            !wdi_wcontains_ci(e->provider, app->search_text) &&
            !wdi_wcontains_ci(e->message, app->search_text)) continue;
        wchar_t idb[24]; _snwprintf(idb, 24, L"%lu", (unsigned long)e->event_id);
        int r = lv_add_row(app->hwnd_list1, row++, -1, e->topic);
        lv_set_cell(app->hwnd_list1, r, 1, e->time_text);
        lv_set_cell(app->hwnd_list1, r, 2, e->level);
        lv_set_cell(app->hwnd_list1, r, 3, idb);
        lv_set_cell(app->hwnd_list1, r, 4, e->provider);
        lv_set_cell(app->hwnd_list1, r, 5, e->message);
    }
    wchar_t summary[256];
    _snwprintf(summary, 256, L"Minidump: %d (%s)  |  WER: %d (%s)  |  Total Listed: %d\r\n%s",
               app->snap.minidump_count, wdi_status_name(app->snap.minidump_status, app->settings.ui_lang_en),
               app->snap.wer_count, wdi_status_name(app->snap.wer_status, app->settings.ui_lang_en),
               row,
               wdi_ui_t(app, L"单击行在下方预览；双击任意事件行弹窗查看完整信息。", L"Select a row to preview; double-click to expand full details."));
    wdi_ui_set_detail_text(app, summary);
}

static void fill_health(WdiApp *app) {
    show_ctl(app->hwnd_search, NULL);
    show_ctl(app->hwnd_btn_clear, wdi_ui_t(app, L"清除", L"Clear"));
    show_ctl(app->hwnd_list1, NULL);
    show_ctl(app->hwnd_detail_wrap, NULL);
    ListView_SetImageList(app->hwnd_list1, NULL, LVSIL_SMALL);
    lv_clear_all(app->hwnd_list1);
    lv_add_col(app, app->hwnd_list1, 0, wdi_ui_t(app, L"类别", L"Category"), 110);
    lv_add_col(app, app->hwnd_list1, 1, wdi_ui_t(app, L"名称", L"Name"), 175);
    lv_add_col(app, app->hwnd_list1, 2, wdi_ui_t(app, L"状态", L"Status"), 90);
    lv_add_col(app, app->hwnd_list1, 3, wdi_ui_t(app, L"摘要（选中下方展开）", L"Summary"), 340);
    lv_add_col(app, app->hwnd_list1, 4, wdi_ui_t(app, L"数据来源", L"Source"), 150);

    int row = 0;
    for (size_t i = 0; i < app->snap.health_count; i++) {
        const WdiHealthItem *h = &app->snap.health[i];
        if (app->search_text[0] &&
            !wdi_wcontains_ci(h->category, app->search_text) &&
            !wdi_wcontains_ci(h->name, app->search_text) &&
            !wdi_wcontains_ci(h->summary, app->search_text)) continue;
        int r = lv_add_row(app->hwnd_list1, row++, -1, h->category);
        lv_set_cell(app->hwnd_list1, r, 1, h->name);
        lv_set_cell(app->hwnd_list1, r, 2, h->status);
        lv_set_cell(app->hwnd_list1, r, 3, h->summary);
        lv_set_cell(app->hwnd_list1, r, 4, h->source);
    }
    wdi_ui_set_detail_text(app, wdi_ui_t(app, L"选中任意行查看完整命令、路径或服务退出码。", L"Select any row to expand full command, path, or exit code."));
}

static void fill_memory(WdiApp *app) {
    if (app->selected_dimm >= (int)app->snap.dimm_count) app->selected_dimm = 0;
    for (size_t i = 0; i < app->snap.dimm_count; i++) {
        const WdiDimmInfo *d = &app->snap.dimms[i];
        wchar_t sz[48], l1[128], l2[128];
        wdi_fmt_bytes(d->capacity_bytes, sz, 48);
        _snwprintf(l1, 128, L"%s \x00B7 %s", d->slot[0] ? d->slot : L"DIMM", sz);
        _snwprintf(l2, 128, L"%s \x00B7 %lu MHz", d->type_name, (unsigned long)d->speed_mhz);
        add_card(app, PAGE_MEMORY, (int)i, (int)i == app->selected_dimm, l1, l2);
    }
    show_ctl(app->hwnd_detail_wrap, NULL);
    WdiStrBuf b; wdi_sb_init(&b);
    wchar_t rt[48], ra[48];
    wdi_fmt_bytes(app->snap.basic.ram_total_bytes, rt, 48);
    wdi_fmt_bytes(app->snap.basic.ram_avail_bytes, ra, 48);
    wdi_sb_appendf(&b, L"Total Physical RAM: %s   |   Available: %s   |   Load: %lu%%\r\n",
                   rt, ra, (unsigned long)app->snap.basic.mem_load_percent);
    wdi_sb_append(&b, L"------------------------------------------------------------------------\r\n");
    if (app->snap.dimm_count == 0) {
        wdi_sb_append(&b, wdi_ui_t(app,
            L"未获取到 SMBIOS Type 17 内存条明细（32 位 Windows XP 缺乏 GetSystemFirmwareTable，仅展示总物理内存）。\r\n",
            L"SMBIOS Type 17 DIMM details unavailable (32-bit Windows XP lacks GetSystemFirmwareTable).\r\n"));
    } else {
        const WdiDimmInfo *d = &app->snap.dimms[app->selected_dimm];
        wchar_t sz[48]; wdi_fmt_bytes(d->capacity_bytes, sz, 48);
        wdi_sb_appendf(&b, L"Slot (插槽位置):   %s\r\nBank / Channel:    %s\r\nManufacturer:      %s\r\nPart Number:       %s\r\nSerial Number:     %s\r\nCapacity:          %s\r\nType:              %s\r\nSpeed:             %lu MHz\r\nVoltage:           %lu mV\r\n",
                       d->slot, d->bank, d->manufacturer, d->part_number, d->serial, sz, d->type_name,
                       (unsigned long)d->speed_mhz, (unsigned long)d->voltage_mv);
    }
    wdi_ui_set_detail_text(app, wdi_sb_cstr(&b));
    wdi_sb_free(&b);
}

static void fill_devices(WdiApp *app) {
    show_ctl(app->hwnd_search, NULL);
    show_ctl(app->hwnd_btn_clear, wdi_ui_t(app, L"清除", L"Clear"));
    show_ctl(app->hwnd_list1, NULL);
    show_ctl(app->hwnd_detail_wrap, NULL);
    ListView_SetImageList(app->hwnd_list1, NULL, LVSIL_SMALL);
    lv_clear_all(app->hwnd_list1);
    lv_add_col(app, app->hwnd_list1, 0, wdi_ui_t(app, L"设备名称", L"Device Name"), 230);
    lv_add_col(app, app->hwnd_list1, 1, wdi_ui_t(app, L"类别", L"Class"), 95);
    lv_add_col(app, app->hwnd_list1, 2, wdi_ui_t(app, L"厂商", L"Vendor"), 130);
    lv_add_col(app, app->hwnd_list1, 3, wdi_ui_t(app, L"驱动版本", L"Driver"), 105);
    lv_add_col_align(app, app->hwnd_list1, 4, wdi_ui_t(app, L"问题码", L"Code"), 62, LVCFMT_RIGHT);
    lv_add_col(app, app->hwnd_list1, 5, wdi_ui_t(app, L"设备实例 ID", L"Instance ID"), 240);

    int row = 0;
    for (size_t i = 0; i < app->snap.pnp_count; i++) {
        const WdiPnpDevice *d = &app->snap.pnp[i];
        if (app->search_text[0] &&
            !wdi_wcontains_ci(d->name, app->search_text) &&
            !wdi_wcontains_ci(d->class_name, app->search_text) &&
            !wdi_wcontains_ci(d->manufacturer, app->search_text) &&
            !wdi_wcontains_ci(d->hardware_id, app->search_text) &&
            !wdi_wcontains_ci(d->instance_id, app->search_text)) continue;
        wchar_t pb[24]; _snwprintf(pb, 24, d->problem_code ? L"%lu" : L"OK", (unsigned long)d->problem_code);
        int r = lv_add_row(app->hwnd_list1, row++, -1, d->name);
        lv_set_cell(app->hwnd_list1, r, 1, d->class_name);
        lv_set_cell(app->hwnd_list1, r, 2, d->manufacturer);
        lv_set_cell(app->hwnd_list1, r, 3, d->driver_ver);
        lv_set_cell(app->hwnd_list1, r, 4, pb);
        lv_set_cell(app->hwnd_list1, r, 5, d->instance_id);
    }
    wdi_ui_set_detail_text(app, wdi_ui_t(app, L"单击任意设备行查看完整实例路径、硬件 ID、INF 和服务。", L"Click any device row to view Instance Path, Hardware ID, INF, and Service."));
}

static void fill_storage(WdiApp *app) {
    if (app->selected_disk >= (int)app->snap.disk_count) app->selected_disk = 0;
    show_ctl(app->hwnd_btn_act[0], app->smart_hex_mode
        ? wdi_ui_t(app, L"原始值: 十六进制 (HEX)", L"Raw: HEX")
        : wdi_ui_t(app, L"原始值: 十进制 (DEC)", L"Raw: DEC"));
    for (size_t i = 0; i < app->snap.disk_count; i++) {
        const WdiDiskInfo *dk = &app->snap.disks[i];
        wchar_t l1[128], l2[128];
        if (dk->has_health && dk->has_temp)
            _snwprintf(l1, 128, L"%s (%d%%) %d \x00B0" L"C", wdi_ui_t(app, L"良好", L"Good"), dk->health_pct, dk->temp_c);
        else if (dk->has_temp)
            _snwprintf(l1, 128, L"Disk %d \x00B7 %d \x00B0" L"C", dk->disk_number, dk->temp_c);
        else
            _snwprintf(l1, 128, L"Disk %d (%s)", dk->disk_number, dk->bus_type);
        COLORREF dcol = (dk->has_health && dk->health_pct < 60) ? RGB(0xC4, 0x2B, 0x1C)
                      : ((dk->has_temp && dk->temp_c >= 60) ? RGB(0x9A, 0x57, 0x00)
                      : ((dk->smart_status == WDI_ST_SUCCESS || dk->has_health) ? RGB(0x10, 0x7C, 0x10)
                      : RGB(0x78, 0x78, 0x78)));
        _snwprintf(l2, 128, L"%s  %s", dk->drive_letters[0] ? dk->drive_letters : L"-", dk->model);
        add_card_dot(app, PAGE_STORAGE, (int)i, (int)i == app->selected_disk, 1, dcol, l1, l2);
    }
    show_ctl(app->hwnd_detail_wrap, NULL);
    show_ctl(app->hwnd_list1, NULL);

    /* Hide empty Cur/Worst columns on NVMe disks so Reference & State stay visible even at 1320x840! */
    int show_cwt = 0;
    if (app->snap.disk_count > 0) {
        const WdiDiskInfo *dk0 = &app->snap.disks[app->selected_disk];
        for (size_t j = 0; j < dk0->attr_count; j++) {
            if (dk0->attrs[j].has_cur_worst_thr) { show_cwt = 1; break; }
        }
    }

    ListView_SetImageList(app->hwnd_list1, NULL, LVSIL_SMALL);
    lv_clear_all(app->hwnd_list1);
    int ci = 0;
    lv_add_col(app, app->hwnd_list1, ci++, L"ID", 42);
    lv_add_col(app, app->hwnd_list1, ci++, wdi_ui_t(app, L"属性名称 (Attribute)", L"Attribute"), 205);
    if (show_cwt) {
        lv_add_col_align(app, app->hwnd_list1, ci++, wdi_ui_t(app, L"当前", L"Cur"), 48, LVCFMT_RIGHT);
        lv_add_col_align(app, app->hwnd_list1, ci++, wdi_ui_t(app, L"最差", L"Worst"), 48, LVCFMT_RIGHT);
    }
    lv_add_col(app, app->hwnd_list1, ci++, wdi_ui_t(app, L"原始值 (Raw)", L"Raw Value"), 180);
    lv_add_col(app, app->hwnd_list1, ci++, wdi_ui_t(app, L"参考标准 (Reference)", L"Reference"), 155);
    lv_add_col(app, app->hwnd_list1, ci++, wdi_ui_t(app, L"状态", L"State"), 78);

    if (app->snap.disk_count == 0) {
        wdi_ui_set_detail_text(app, wdi_ui_t(app, L"未枚举到物理磁盘（请尝试点击全面扫描或以管理员身份运行）。", L"No physical disks enumerated (try Full Scan or Administrator mode)."));
        return;
    }

    const WdiDiskInfo *dk = &app->snap.disks[app->selected_disk];
    wchar_t sz[48]; wdi_fmt_bytes(dk->size_bytes, sz, 48);
    WdiStrBuf b; wdi_sb_init(&b);
    wdi_sb_appendf(&b, L"%s : %s  |  FW: %s  |  Bus: %s\r\n",
                   dk->model, sz, dk->firmware[0] ? dk->firmware : L"-", dk->bus_type);
    wdi_sb_appendf(&b, L"Part: %s  |  Letters: %s  |  Serial: %s  |  Temp: %d \x00B0" L"C  |  Health: %d%%\r\n",
                   dk->partition_style, dk->drive_letters[0] ? dk->drive_letters : L"-",
                   dk->serial[0] ? dk->serial : L"-",
                   dk->has_temp ? dk->temp_c : -1,
                   dk->has_health ? dk->health_pct : -1);
    wdi_sb_appendf(&b, L"POH: %I64u h  |  Cycles: %I64u  |  SMART Source: %s (%s)",
                   dk->power_on_hours, dk->power_cycles,
                   dk->smart_source, wdi_status_name(dk->smart_status, app->settings.ui_lang_en));
    if (app->snap.vol_count > 0) {
        wdi_sb_append(&b, L"\r\nVolumes: ");
        for (size_t vi = 0; vi < app->snap.vol_count; vi++) {
            const WdiVolumeInfo *vol = &app->snap.volumes[vi];
            wdi_sb_appendf(&b, L"%s%s(%s, Dirty=%s)", vi ? L" \x00B7 " : L"", vol->drive_letter,
                           vol->fs_name[0] ? vol->fs_name : L"?",
                           vol->is_dirty == 1 ? L"DIRTY" : (vol->is_dirty == 0 ? L"Clean" : L"Unknown"));
        }
    }
    wdi_ui_set_detail_text(app, wdi_sb_cstr(&b));
    wdi_sb_free(&b);

    for (size_t j = 0; j < dk->attr_count; j++) {
        const WdiSmartAttr *a = &dk->attrs[j];
        wchar_t idh[12], cb[16], wb[16], rb[80];
        _snwprintf(idh, 12, L"%02X", a->id);
        _snwprintf(cb, 16, a->has_cur_worst_thr ? L"%u" : L"-", a->cur);
        _snwprintf(wb, 16, a->has_cur_worst_thr ? L"%u" : L"-", a->worst);
        if (app->smart_hex_mode) _snwprintf(rb, 80, L"0x%I64X", (unsigned long long)a->raw);
        else wdi_wcopy(rb, 80, a->raw_text);
        int col = 1;
        int r = lv_add_row(app->hwnd_list1, (int)j, -1, idh);
        lv_set_cell(app->hwnd_list1, r, col++, a->name);
        if (show_cwt) {
            lv_set_cell(app->hwnd_list1, r, col++, cb);
            lv_set_cell(app->hwnd_list1, r, col++, wb);
        }
        lv_set_cell(app->hwnd_list1, r, col++, rb);
        lv_set_cell(app->hwnd_list1, r, col++, a->reference);
        lv_set_cell(app->hwnd_list1, r, col++, a->status);
    }
}

static void fill_displays(WdiApp *app) {
    if (app->selected_display >= (int)app->snap.display_count) app->selected_display = 0;
    for (size_t i = 0; i < app->snap.display_count; i++) {
        const WdiDisplayInfo *d = &app->snap.displays[i];
        wchar_t l1[128], l2[128];
        _snwprintf(l1, 128, L"%s %u: %s%s", wdi_ui_t(app, L"显示器", L"Display"), (unsigned)(i + 1),
                   d->monitor_name, d->is_primary ? wdi_ui_t(app, L" (主)", L" (Main)") : L"");
        _snwprintf(l2, 128, L"%dx%d, %d Hz \x00B7 %d%%", d->width_px, d->height_px, d->refresh_hz,
                   d->scale_pct > 0 ? d->scale_pct : 100);
        add_card(app, PAGE_DISPLAYS, (int)i, (int)i == app->selected_display, l1, l2);
    }
    show_ctl(app->hwnd_detail_wrap, NULL);
    show_ctl(app->hwnd_list1, NULL);
    lv_clear_all(app->hwnd_list1);
    lv_add_col(app, app->hwnd_list1, 0, wdi_ui_t(app, L"EDID 时序项", L"Timing"), 135);
    lv_add_col_align(app, app->hwnd_list1, 1, wdi_ui_t(app, L"总计 (Total)", L"Total"), 100, LVCFMT_RIGHT);
    lv_add_col_align(app, app->hwnd_list1, 2, wdi_ui_t(app, L"有效显示 (Active)", L"Active"), 115, LVCFMT_RIGHT);
    lv_add_col_align(app, app->hwnd_list1, 3, wdi_ui_t(app, L"前沿 (Front Porch)", L"Front Porch"), 125, LVCFMT_RIGHT);
    lv_add_col_align(app, app->hwnd_list1, 4, wdi_ui_t(app, L"同步宽度 (Sync)", L"Sync Width"), 115, LVCFMT_RIGHT);
    lv_add_col(app, app->hwnd_list1, 5, wdi_ui_t(app, L"极性 / 像素时钟", L"Polarity / PClk"), 180);

    if (app->snap.display_count == 0) {
        wdi_ui_set_detail_text(app, wdi_ui_t(app, L"未扫描到已连接显示器。", L"No connected displays found."));
        return;
    }
    const WdiDisplayInfo *d = &app->snap.displays[app->selected_display];
    WdiStrBuf b; wdi_sb_init(&b);
    wdi_sb_appendf(&b, L"GPU: %s   |   Mode: %dx%d @ %d Hz (%d bpp)   |   Scale: %d%%\r\n",
                   d->gpu_name, d->width_px, d->height_px, d->refresh_hz, d->bpp,
                   d->scale_pct > 0 ? d->scale_pct : -1);
    wdi_sb_appendf(&b, L"EDID: Mfr=%s  Model=%s  Date=%s  Size=%s  Serial=%s",
                   d->edid_mfr[0] ? d->edid_mfr : L"-", d->edid_model[0] ? d->edid_model : L"-",
                   d->edid_date[0] ? d->edid_date : L"-", d->phys_size[0] ? d->phys_size : L"-",
                   d->edid_serial[0] ? d->edid_serial : L"-");
    if (d->pixel_clock_khz > 0)
        wdi_sb_appendf(&b, L"\r\nPixel Clock: %.2f MHz   |   Polarity: %s", d->pixel_clock_khz / 1000.0, d->polarity[0] ? d->polarity : L"-");
    wdi_ui_set_detail_text(app, wdi_sb_cstr(&b));
    wdi_sb_free(&b);

    if (d->pixel_clock_khz > 0) {
        wchar_t t0[32], t1[32], t2[32], t3[32], t4[64];
        wchar_t pol_h[24] = L"\x2014", pol_v[24] = L"\x2014";
        if (d->polarity[0]) {
            const wchar_t *slash = wcschr(d->polarity, L'/');
            if (slash) {
                size_t hl = (size_t)(slash - d->polarity);
                while (hl > 0 && d->polarity[hl - 1] == L' ') hl--;
                if (hl >= 23) hl = 23;
                memcpy(pol_h, d->polarity, hl * sizeof(wchar_t)); pol_h[hl] = L'\0';
                const wchar_t *vs = slash + 1;
                while (*vs == L' ') vs++;
                wdi_wcopy(pol_v, 24, vs);
            } else {
                wdi_wcopy(pol_h, 24, d->polarity);
            }
        }
        _snwprintf(t0, 32, L"%d", d->h_active + d->h_blank);
        _snwprintf(t1, 32, L"%d", d->h_active);
        _snwprintf(t2, 32, L"%d", d->h_fp);
        _snwprintf(t3, 32, L"%d", d->h_sync);
        _snwprintf(t4, 64, L"%s  (%.2f MHz)", pol_h, d->pixel_clock_khz / 1000.0);
        int r = lv_add_row(app->hwnd_list1, 0, -1, L"Horizontal (px)");
        lv_set_cell(app->hwnd_list1, r, 1, t0); lv_set_cell(app->hwnd_list1, r, 2, t1);
        lv_set_cell(app->hwnd_list1, r, 3, t2); lv_set_cell(app->hwnd_list1, r, 4, t3);
        lv_set_cell(app->hwnd_list1, r, 5, t4);

        _snwprintf(t0, 32, L"%d", d->v_active + d->v_blank);
        _snwprintf(t1, 32, L"%d", d->v_active);
        _snwprintf(t2, 32, L"%d", d->v_fp);
        _snwprintf(t3, 32, L"%d", d->v_sync);
        r = lv_add_row(app->hwnd_list1, 1, -1, L"Vertical (lines)");
        lv_set_cell(app->hwnd_list1, r, 1, t0); lv_set_cell(app->hwnd_list1, r, 2, t1);
        lv_set_cell(app->hwnd_list1, r, 3, t2); lv_set_cell(app->hwnd_list1, r, 4, t3);
        lv_set_cell(app->hwnd_list1, r, 5, pol_v);
    }
}

static int audio_sort_rank(const WdiAudioItem *a) {
    if (wdi_wstreq_ci(a->direction, L"Controller")) return 5;
    if (wdi_wstreq_ci(a->state, L"Active")) {
        if (wdi_wstreq_ci(a->direction, L"Render")) return a->is_default_play ? 0 : 1;
        return a->is_default_rec ? 2 : 3;
    }
    if (wdi_wstreq_ci(a->state, L"Disabled")) return 4;
    if (wdi_wstreq_ci(a->state, L"Unplugged")) return 6;
    return 7;
}

static void fill_audio(WdiApp *app) {
    /* Never call SetWindowTextW(hwnd_search) inside fill_audio — fixes P0 stack overflow crash! */
    show_ctl(app->hwnd_search, NULL);
    show_ctl(app->hwnd_btn_clear, wdi_ui_t(app, L"清除", L"Clear"));
    show_ctl(app->hwnd_chk_opt1, wdi_ui_t(app, L"显示已禁用 / 断开 / 不存在端点", L"Show Disabled / Unplugged / NotPresent"));
    SendMessageW(app->hwnd_chk_opt1, BM_SETCHECK, app->audio_show_inactive ? BST_CHECKED : BST_UNCHECKED, 0);
    show_ctl(app->hwnd_list1, NULL);
    show_ctl(app->hwnd_detail_wrap, NULL);
    show_ctl(app->hwnd_btn_act[0], wdi_ui_t(app, L"复制名称", L"Copy Name"));
    show_ctl(app->hwnd_btn_act[1], wdi_ui_t(app, L"复制 ID", L"Copy ID"));

    const wchar_t *def_play = L"-", *def_rec = L"-";
    int hidden_cnt = 0;
    for (size_t i = 0; i < app->snap.audio_count; i++) {
        if (app->snap.audio[i].is_default_play) def_play = app->snap.audio[i].name;
        if (app->snap.audio[i].is_default_rec) def_rec = app->snap.audio[i].name;
        if (!wdi_wstreq_ci(app->snap.audio[i].state, L"Active")) hidden_cnt++;
    }
    /* selected=2 marks read-only info summary card (subtle border, distinct from clickable cards) */
    add_card(app, PAGE_AUDIO, 0, 2, wdi_ui_t(app, L"默认播放设备", L"Default Playback"), def_play);
    add_card(app, PAGE_AUDIO, 1, 2, wdi_ui_t(app, L"默认录音设备", L"Default Recording"), def_rec);

    lv_clear_all(app->hwnd_list1);
    lv_add_col(app, app->hwnd_list1, 0, wdi_ui_t(app, L"方向", L"Dir"), 78);
    lv_add_col(app, app->hwnd_list1, 1, wdi_ui_t(app, L"设备名称", L"Device Name"), 320);
    lv_add_col(app, app->hwnd_list1, 2, wdi_ui_t(app, L"状态", L"State"), 64);
    lv_add_col(app, app->hwnd_list1, 3, wdi_ui_t(app, L"默认标识", L"Default"), 96);
    lv_add_col(app, app->hwnd_list1, 4, wdi_ui_t(app, L"格式 / 总线", L"Format / Bus"), 132);
    lv_add_col(app, app->hwnd_list1, 5, wdi_ui_t(app, L"驱动 / 来源", L"Source"), 102);

    int row = 0;
    for (int rank = 0; rank <= 7; rank++) {
        for (size_t i = 0; i < app->snap.audio_count; i++) {
            const WdiAudioItem *a = &app->snap.audio[i];
            if (audio_sort_rank(a) != rank) continue;
            if (!app->audio_show_inactive && !wdi_wstreq_ci(a->state, L"Active")) continue;
            if (app->search_text[0] && !wdi_wcontains_ci(a->name, app->search_text) && !wdi_wcontains_ci(a->endpoint_id, app->search_text)) continue;
            int r = lv_add_row_param(app->hwnd_list1, row++, -1, a->direction, (LPARAM)i);
            lv_set_cell(app->hwnd_list1, r, 1, a->name);
            lv_set_cell(app->hwnd_list1, r, 2, a->state);
            wchar_t def_lbl[48] = L"-";
            if (a->is_default_play && a->is_default_comm) wdi_wcopy(def_lbl, 48, L"DefPlay+Comm");
            else if (a->is_default_rec && a->is_default_comm) wdi_wcopy(def_lbl, 48, L"DefRec+Comm");
            else if (a->is_default_play) wdi_wcopy(def_lbl, 48, L"DefaultPlay");
            else if (a->is_default_rec) wdi_wcopy(def_lbl, 48, L"DefaultRec");
            else if (a->is_default_comm) wdi_wcopy(def_lbl, 48, L"DefaultComm");
            lv_set_cell(app->hwnd_list1, r, 3, def_lbl);
            lv_set_cell(app->hwnd_list1, r, 4, a->format_text[0] ? a->format_text : (a->form_factor[0] ? a->form_factor : a->bus));
            lv_set_cell(app->hwnd_list1, r, 5, a->driver_or_ctrl);
        }
    }
    wchar_t note[256];
    _snwprintf(note, 256, app->settings.ui_lang_en
        ? L"Showing %d items (%d inactive hidden unless checked; TXT report keeps all). Click a row to view full EndpointId."
        : L"当前显示 %d 项（另有 %d 个已禁用/断开/不存在端点默认折叠，勾选可展开；TXT 报告完整保留全部原始枚举）。选中行查看完整端点 ID。",
        row, hidden_cnt);
    wdi_ui_set_detail_text(app, note);
}

static void fill_network(WdiApp *app) {
    show_ctl(app->hwnd_chk_opt1, wdi_ui_t(app, L"显示虚拟 / 筛选 / 未连接接口", L"Show virtual / filter / NotPresent"));
    SendMessageW(app->hwnd_chk_opt1, BM_SETCHECK, app->net_show_virtual ? BST_CHECKED : BST_UNCHECKED, 0);
    show_ctl(app->hwnd_chk_opt2, wdi_ui_t(app, L"隐藏 TIME_WAIT 连接", L"Hide TIME_WAIT"));
    SendMessageW(app->hwnd_chk_opt2, BM_SETCHECK, app->net_hide_timewait ? BST_CHECKED : BST_UNCHECKED, 0);

    /* Ensure selected_adapter is actually visible under current filter (prefer Up adapter)! */
    int sel_visible = 0;
    if (app->selected_adapter >= 0 && app->selected_adapter < (int)app->snap.adapter_count) {
        const WdiNetAdapter *cur = &app->snap.adapters[app->selected_adapter];
        if (app->net_show_virtual || !cur->is_virtual_or_filter) sel_visible = 1;
    }
    if (!sel_visible) {
        int fallback = -1, first_up = -1;
        for (size_t i = 0; i < app->snap.adapter_count; i++) {
            const WdiNetAdapter *na = &app->snap.adapters[i];
            if (!app->net_show_virtual && na->is_virtual_or_filter) continue;
            if (fallback < 0) fallback = (int)i;
            if (first_up < 0 && wdi_wstreq_ci(na->status, L"Up")) first_up = (int)i;
        }
        app->selected_adapter = (first_up >= 0) ? first_up : fallback;
    }

    int cards_shown = 0;
    for (size_t i = 0; i < app->snap.adapter_count && cards_shown < 8; i++) {
        const WdiNetAdapter *na = &app->snap.adapters[i];
        if (!app->net_show_virtual && na->is_virtual_or_filter) continue;
        wchar_t l1[128], l2[128];
        _snwprintf(l1, 128, L"%s (%s)", na->name, na->status);
        _snwprintf(l2, 128, L"%s", na->ipv4[0] ? na->ipv4 : na->type_name);
        COLORREF ncol = wdi_wstreq_ci(na->status, L"Up") ? RGB(0x10, 0x7C, 0x10)
                      : (wdi_wstreq_ci(na->status, L"NotPresent") ? RGB(0x9E, 0x9E, 0x9E)
                      : RGB(0x70, 0x70, 0x70));
        add_card_dot(app, PAGE_NETWORK, (int)i, (int)i == app->selected_adapter, 1, ncol, l1, l2);
        cards_shown++;
    }

    show_ctl(app->hwnd_detail_wrap, NULL);
    show_ctl(app->hwnd_list1, NULL);
    if (app->selected_adapter >= 0 && app->selected_adapter < (int)app->snap.adapter_count) {
        const WdiNetAdapter *na = &app->snap.adapters[app->selected_adapter];
        WdiStrBuf b; wdi_sb_init(&b);
        wdi_sb_appendf(&b, L"%s (%s)\r\nStatus=%s | Type=%s | MAC=%s | MTU=%lu | DHCP=%s | Speed=%I64u Mbps\r\n",
                       na->name, na->desc, na->status, na->type_name, na->mac[0] ? na->mac : L"-",
                       (unsigned long)na->mtu, na->dhcp_enabled == 1 ? L"Yes" : L"No",
                       na->speed_bps / 1000000ULL);
        wdi_sb_appendf(&b, L"IPv4: %s  |  IPv6: %s\r\nGateway: %s  |  DNS: %s\r\nProxy: %s (%s)  |  Firewall(D/P/Pub): %d/%d/%d  |  Hosts: %d",
                       na->ipv4[0] ? na->ipv4 : L"-", na->ipv6[0] ? na->ipv6 : L"-",
                       na->gateway[0] ? na->gateway : L"-", na->dns[0] ? na->dns : L"-",
                       app->snap.sys_proxy_enabled ? L"ON" : L"OFF", app->snap.sys_proxy_server,
                       app->snap.fw_domain, app->snap.fw_private, app->snap.fw_public, app->snap.hosts_entry_count);
        if (na->wlan_ssid[0]) {
            wdi_sb_appendf(&b, L"\r\nWLAN: SSID=%s  |  %s  |  Signal=%d%%  |  Rx/Tx=%d/%d Mbps",
                           na->wlan_ssid, na->wlan_phy, na->wlan_signal, na->wlan_rx_mbps, na->wlan_tx_mbps);
        }
        wdi_ui_set_detail_text(app, wdi_sb_cstr(&b));
        wdi_sb_free(&b);
    } else {
        wdi_ui_set_detail_text(app, wdi_ui_t(app, L"当前筛选下无匹配的网络适配器（可勾选上方「显示虚拟 / 筛选 / 未连接接口」）。", L"No matching network adapters under current filter."));
    }

    lv_clear_all(app->hwnd_list1);
    lv_add_col(app, app->hwnd_list1, 0, wdi_ui_t(app, L"协议", L"Proto"), 50);
    lv_add_col(app, app->hwnd_list1, 1, wdi_ui_t(app, L"本地地址:端口", L"Local Endpoint"), 132);
    lv_add_col(app, app->hwnd_list1, 2, wdi_ui_t(app, L"远程地址:端口", L"Remote Endpoint"), 132);
    lv_add_col(app, app->hwnd_list1, 3, wdi_ui_t(app, L"状态", L"State"), 92);
    lv_add_col_align(app, app->hwnd_list1, 4, L"PID", 54, LVCFMT_RIGHT);
    lv_add_col(app, app->hwnd_list1, 5, wdi_ui_t(app, L"进程名", L"Process"), 106);
    lv_add_col(app, app->hwnd_list1, 6, wdi_ui_t(app, L"进程路径", L"Process Path"), 180);

    int row = 0;
    for (size_t i = 0; i < app->snap.conn_count; i++) {
        const WdiNetConn *c = &app->snap.conns[i];
        if (app->net_hide_timewait && wdi_wstreq_ci(c->state, L"TIME_WAIT")) continue;
        wchar_t pb[24]; _snwprintf(pb, 24, L"%lu", (unsigned long)c->pid);
        int r = lv_add_row(app->hwnd_list1, row++, -1, c->proto);
        lv_set_cell(app->hwnd_list1, r, 1, c->local_ep);
        lv_set_cell(app->hwnd_list1, r, 2, c->remote_ep);
        lv_set_cell(app->hwnd_list1, r, 3, c->state);
        lv_set_cell(app->hwnd_list1, r, 4, pb);
        lv_set_cell(app->hwnd_list1, r, 5, c->proc_name);
        lv_set_cell(app->hwnd_list1, r, 6, c->proc_path);
    }
}

static void fill_reports(WdiApp *app) {
    show_ctl(app->hwnd_btn_act[0], wdi_ui_t(app, L"打开原始报告", L"Open Raw TXT"));
    show_ctl(app->hwnd_btn_act[1], wdi_ui_t(app, L"导出脱敏分享副本", L"Export Shareable"));
    show_ctl(app->hwnd_btn_act[2], wdi_ui_t(app, L"导入报告 (.txt)", L"Import (.txt)"));
    show_ctl(app->hwnd_btn_act[3], wdi_ui_t(app, L"复制 SHA-256", L"Copy SHA-256"));
    show_ctl(app->hwnd_detail, NULL);

    if (app->snap.is_imported_report && app->snap.imported_text) {
        SetWindowTextW(app->hwnd_detail, app->snap.imported_text);
    } else if (app->has_snap) {
        WdiStrBuf txt; wdi_sb_init(&txt);
        wdi_generate_txt_report(&app->snap, app->settings.report_lang, &txt);
        SetWindowTextW(app->hwnd_detail, wdi_sb_cstr(&txt));
        wdi_sb_free(&txt);
    } else {
        SetWindowTextW(app->hwnd_detail, wdi_ui_t(app,
            L"尚未加载报告内容 — 请执行扫描，或点击「导入报告 (.txt)」加载本机或他人分享的报告。",
            L"No report loaded yet — run a scan or click Import (.txt)."));
    }
}

static void fill_history(WdiApp *app) {
    show_ctl(app->hwnd_search, NULL);
    show_ctl(app->hwnd_btn_clear, wdi_ui_t(app, L"清除", L"Clear"));
    show_ctl(app->hwnd_btn_act[0], wdi_ui_t(app, L"刷新", L"Refresh"));
    show_ctl(app->hwnd_btn_act[1], wdi_ui_t(app, L"打开 TXT", L"Open TXT"));
    show_ctl(app->hwnd_btn_act[2], wdi_ui_t(app, L"软件内查看", L"View In App"));
    show_ctl(app->hwnd_btn_act[3], wdi_ui_t(app, L"对比报告", L"Diff"));
    show_ctl(app->hwnd_btn_act[4], wdi_ui_t(app, L"删除", L"Delete"));
    show_ctl(app->hwnd_list1, NULL);

    lv_clear_all(app->hwnd_list1);
    lv_add_col(app, app->hwnd_list1, 0, wdi_ui_t(app, L"文件名", L"File Name"), 340);
    lv_add_col(app, app->hwnd_list1, 1, wdi_ui_t(app, L"模式", L"Mode"), 95);
    lv_add_col_align(app, app->hwnd_list1, 2, wdi_ui_t(app, L"大小", L"Size"), 95, LVCFMT_RIGHT);
    lv_add_col(app, app->hwnd_list1, 3, wdi_ui_t(app, L"修改时间", L"Modified"), 155);

    int row = 0;
    for (size_t i = 0; i < app->history_count; i++) {
        const WdiHistoryEntry *e = &app->history[i];
        if (app->search_text[0] && !wdi_wcontains_ci(e->filename, app->search_text)) continue;
        wchar_t sz[48]; wdi_fmt_bytes(e->size_bytes, sz, 48);
        int r = lv_add_row(app->hwnd_list1, row++, -1, e->filename);
        lv_set_cell(app->hwnd_list1, r, 1, e->mode);
        lv_set_cell(app->hwnd_list1, r, 2, sz);
        lv_set_cell(app->hwnd_list1, r, 3, e->time_utc);
    }
}

static void fill_settings(WdiApp *app) {
    SendMessageW(app->hwnd_set_uicombo, CB_SETCURSEL, app->settings.ui_lang_en ? 1 : 0, 0);
    SendMessageW(app->hwnd_set_repcombo, CB_SETCURSEL, app->settings.report_lang, 0);
    SendMessageW(app->hwnd_set_autoelev, BM_SETCHECK, app->settings.auto_elevate ? BST_CHECKED : BST_UNCHECKED, 0);
    SendMessageW(app->hwnd_set_red[0], BM_SETCHECK, app->settings.redact_hostname ? BST_CHECKED : BST_UNCHECKED, 0);
    SendMessageW(app->hwnd_set_red[1], BM_SETCHECK, app->settings.redact_paths ? BST_CHECKED : BST_UNCHECKED, 0);
    SendMessageW(app->hwnd_set_red[2], BM_SETCHECK, app->settings.redact_serials ? BST_CHECKED : BST_UNCHECKED, 0);
    SendMessageW(app->hwnd_set_red[3], BM_SETCHECK, app->settings.redact_mac ? BST_CHECKED : BST_UNCHECKED, 0);
    SendMessageW(app->hwnd_set_red[4], BM_SETCHECK, app->settings.redact_ipv4 ? BST_CHECKED : BST_UNCHECKED, 0);
    SendMessageW(app->hwnd_set_red[5], BM_SETCHECK, app->settings.redact_pnp ? BST_CHECKED : BST_UNCHECKED, 0);
    SendMessageW(app->hwnd_set_red[6], BM_SETCHECK, BST_UNCHECKED, 0);
    EnableWindow(app->hwnd_set_red[6], FALSE);

    SetWindowTextW(app->hwnd_set_autoelev, wdi_ui_t(app, L"启动时自动请求管理员权限（Vista 及以上 UAC）", L"Request Admin (UAC) on startup (Vista+)"));
    const wchar_t *rlbls_zh[7] = {
        L"脱敏计算机名", L"脱敏本地路径 / 用户名", L"脱敏硬件序列号",
        L"脱敏 MAC 地址", L"脱敏 IPv4 地址", L"脱敏 PnP 唯一实例后缀",
        L"自动脱敏 IPv6 地址（安全锁定关闭：完整保留 IPv6 地址）"
    };
    const wchar_t *rlbls_en[7] = {
        L"Redact Hostname", L"Redact Local Paths / Username", L"Redact Hardware Serial Numbers",
        L"Redact MAC Addresses", L"Redact IPv4 Addresses", L"Redact PnP Unique Suffixes",
        L"Auto-Redact IPv6 (Locked OFF: preserves full IPv6 addresses)"
    };
    for (int i = 0; i < 7; i++) SetWindowTextW(app->hwnd_set_red[i], app->settings.ui_lang_en ? rlbls_en[i] : rlbls_zh[i]);
    SetWindowTextW(app->hwnd_set_btn_unred, wdi_ui_t(app, L"一键关闭脱敏（完整诊断）", L"Disable Redaction (Full Diag)"));
    SetWindowTextW(app->hwnd_set_btn_restred, wdi_ui_t(app, L"恢复默认隐私脱敏", L"Restore Default Redaction"));
    SetWindowTextW(app->hwnd_set_lbl_path, wdi_ui_t(app, L"便携数据根目录（可自由修改）：", L"Portable Data Root (editable):"));
    wchar_t long_root[MAX_PATH];
    wdi_ui_expand_long_path(app->settings.portable_root, long_root);
    SetWindowTextW(app->hwnd_set_edit_root, long_root);
    SetWindowTextW(app->hwnd_set_btn_browse, wdi_ui_t(app, L"更改目录...", L"Browse..."));
    SetWindowTextW(app->hwnd_set_btn_reset, wdi_ui_t(app, L"恢复默认", L"Reset"));
    SetWindowTextW(app->hwnd_set_btn_save, wdi_ui_t(app, L"保存便携设置", L"Save Settings"));
    SetWindowTextW(app->hwnd_set_btn_elev, wdi_ui_t(app, L"以管理员身份重启 (UAC)", L"Restart as Admin (UAC)"));

    wchar_t rep_p[MAX_PATH], ini_p[MAX_PATH];
    _snwprintf(rep_p, MAX_PATH, L"%s: %s\\Reports", wdi_ui_t(app, L"报告目录", L"Reports"), long_root);
    _snwprintf(ini_p, MAX_PATH, L"%s: %s\\wdi_legacy_settings.ini", wdi_ui_t(app, L"配置文件", L"Config"), long_root);
    SetWindowTextW(app->hwnd_set_lbl_rep, rep_p);
    SetWindowTextW(app->hwnd_set_lbl_ini, ini_p);
    ShowWindow(app->hwnd_set_panel, SW_SHOW);
}

void wdi_pages_show_current(WdiApp *app) {
    app->suppress_notify++;
    wdi_pages_hide_all(app);
    switch (app->current_page) {
        case PAGE_OVERVIEW:    fill_overview(app); break;
        case PAGE_RUNTIMES:    fill_runtimes(app); break;
        case PAGE_DIAGNOSTICS: fill_diagnostics(app); break;
        case PAGE_EVENTS:      fill_events(app); break;
        case PAGE_HEALTH:      fill_health(app); break;
        case PAGE_MEMORY:      fill_memory(app); break;
        case PAGE_DEVICES:     fill_devices(app); break;
        case PAGE_STORAGE:     fill_storage(app); break;
        case PAGE_DISPLAYS:    fill_displays(app); break;
        case PAGE_AUDIO:       fill_audio(app); break;
        case PAGE_NETWORK:     fill_network(app); break;
        case PAGE_REPORTS:     fill_reports(app); break;
        case PAGE_HISTORY:     fill_history(app); break;
        case PAGE_SETTINGS:    fill_settings(app); break;
    }
    app->suppress_notify--;
}

/* Helper: flow buttons horizontally with automatic wrap when row gets narrow */
static int flow_buttons(WdiApp *app, HWND *btns, int count, int x0, int y0, int max_w, int gap) {
    int cx = x0, cy = y0;
    for (int i = 0; i < count; i++) {
        int bw = wdi_measure_btn_w(app, btns[i], 0, 56);
        if (cx > x0 && cx + bw > x0 + max_w) {
            cx = x0;
            cy += app->btn_h + gap;
        }
        MoveWindow(btns[i], cx, cy, bw, app->btn_h, TRUE);
        cx += bw + gap;
    }
    return (cy - y0) + app->btn_h;
}

static int fit_detail_wrap_height(WdiApp *app, int x, int dy, int w, int min_lines, int max_lines) {
    /* Resize horizontally first so Edit recomputes exact wrapped line count at this viewport width! */
    int guess_h = min_lines * app->font_h + wdi_s(app, 14);
    MoveWindow(app->hwnd_detail_wrap, x, dy, w, guess_h, FALSE);
    int lines = (int)SendMessageW(app->hwnd_detail_wrap, EM_GETLINECOUNT, 0, 0);
    if (lines < min_lines) lines = min_lines;
    if (lines > max_lines) lines = max_lines;
    int dh = lines * app->font_h + wdi_s(app, 14);
    MoveWindow(app->hwnd_detail_wrap, x, dy, w, dh, TRUE);
    return dh;
}

static int settings_section_y(WdiApp *app, int width, int scroll_y, int *out_sec_y) {
    int pad = wdi_s(app, 8);
    int gap = wdi_s(app, 4);
    int bh = app->btn_h;
    int ch = app->font_h + wdi_s(app, 4);
    int eh = app->font_h + wdi_s(app, 5);
    int sec_h = app->font_h + wdi_s(app, 8);
    int y = pad - scroll_y;
    int w = width - pad * 2;
    if (w < 200) w = 200;

    if (out_sec_y) out_sec_y[0] = y;
    y += sec_h;
    /* External labels live left of ComboBoxes in wdi_pages_paint_settings */
    int lbl_w = wdi_s(app, 78);
    int cb1_w = wdi_s(app, 145);
    int cb2_w = wdi_s(app, 185);
    if (app->hwnd_set_uicombo && app->hwnd_set_repcombo) {
        MoveWindow(app->hwnd_set_uicombo, pad + lbl_w, y, cb1_w, wdi_s(app, 160), TRUE);
        int x2 = pad + lbl_w + cb1_w + wdi_s(app, 20);
        if (x2 + lbl_w + cb2_w <= pad + w) {
            MoveWindow(app->hwnd_set_repcombo, x2 + lbl_w, y, cb2_w, wdi_s(app, 160), TRUE);
            y += bh + gap;
        } else {
            y += bh + gap;
            MoveWindow(app->hwnd_set_repcombo, pad + lbl_w, y, cb2_w, wdi_s(app, 160), TRUE);
            y += bh + gap;
        }
    }
    if (app->hwnd_set_autoelev) MoveWindow(app->hwnd_set_autoelev, pad, y, w, ch, TRUE);
    y += ch + gap * 2;

    if (out_sec_y) out_sec_y[1] = y;
    y += sec_h;
    if (w >= wdi_s(app, 520)) {
        int cw = w / 2;
        for (int i = 0; i < 6; i++) {
            int col = i % 2, row = i / 2;
            MoveWindow(app->hwnd_set_red[i], pad + col * cw, y + row * (ch + wdi_s(app, 3)), cw - gap, ch, TRUE);
        }
        y += 3 * (ch + wdi_s(app, 3)) + wdi_s(app, 2);
    } else {
        for (int i = 0; i < 6; i++) {
            MoveWindow(app->hwnd_set_red[i], pad, y, w, ch, TRUE);
            y += ch + wdi_s(app, 3);
        }
    }
    MoveWindow(app->hwnd_set_red[6], pad, y, w, ch, TRUE);
    y += ch + gap;
    HWND rbtns[2] = { app->hwnd_set_btn_unred, app->hwnd_set_btn_restred };
    y += flow_buttons(app, rbtns, 2, pad, y, w, gap) + gap * 2;

    if (out_sec_y) out_sec_y[2] = y;
    y += sec_h;
    MoveWindow(app->hwnd_set_lbl_path, pad, y, w, eh, TRUE);
    y += eh + wdi_s(app, 2);
    int brw = wdi_measure_btn_w(app, app->hwnd_set_btn_browse, 0, 80);
    int rsw = wdi_measure_btn_w(app, app->hwnd_set_btn_reset, 0, 72);
    int ew = w - brw - rsw - gap * 2;
    if (ew < wdi_s(app, 120)) ew = wdi_s(app, 120);
    MoveWindow(app->hwnd_set_edit_root, pad, y, ew, bh, TRUE);
    MoveWindow(app->hwnd_set_btn_browse, pad + ew + gap, y, brw, bh, TRUE);
    MoveWindow(app->hwnd_set_btn_reset, pad + ew + brw + gap * 2, y, rsw, bh, TRUE);
    y += bh + gap;
    MoveWindow(app->hwnd_set_lbl_rep, pad, y, w, eh, TRUE);
    y += eh;
    MoveWindow(app->hwnd_set_lbl_ini, pad, y, w, eh, TRUE);
    y += eh + gap * 2;
    HWND sbtns[2] = { app->hwnd_set_btn_save, app->hwnd_set_btn_elev };
    y += flow_buttons(app, sbtns, 2, pad, y, w, gap) + pad * 3;

    return y + scroll_y;
}

int wdi_pages_layout_settings_panel(WdiApp *app, int width, int scroll_y) {
    return settings_section_y(app, width, scroll_y, NULL);
}

void wdi_pages_paint_settings(WdiApp *app, HDC hdc, int width, int scroll_y) {
    int pad = wdi_s(app, 8);
    int gap = wdi_s(app, 4);
    int bh = app->btn_h;
    int ch = app->font_h + wdi_s(app, 4);
    int sec_h = app->font_h + wdi_s(app, 8);
    int lbl_w = wdi_s(app, 78);
    int cb1_w = wdi_s(app, 145);
    int cb2_w = wdi_s(app, 185);
    int w = width - pad * 2;
    if (w < 200) w = 200;

    int sec_y[3] = { 0, 0, 0 };
    sec_y[0] = pad - scroll_y;
    int y = sec_y[0] + sec_h;
    int row1_y = y;
    int x2 = pad + lbl_w + cb1_w + wdi_s(app, 20);
    int side_by_side = (x2 + lbl_w + cb2_w <= pad + w);
    int row2_y = side_by_side ? y : (y + bh + gap);
    y = row2_y + bh + gap + ch + gap * 2;
    sec_y[1] = y;
    y += sec_h;
    if (w >= wdi_s(app, 520)) y += 3 * (ch + wdi_s(app, 3)) + wdi_s(app, 2);
    else y += 6 * (ch + wdi_s(app, 3));
    y += ch + gap + bh + gap * 2;
    sec_y[2] = y;

    const wchar_t *titles_zh[3] = {
        L"语言与启动",
        L"分享报告隐私脱敏",
        L"便携数据目录"
    };
    const wchar_t *titles_en[3] = {
        L"Language & Startup",
        L"Privacy Redaction (Shareable Copies)",
        L"Portable Data Directory"
    };

    SetBkMode(hdc, TRANSPARENT);
    HPEN op = (HPEN)SelectObject(hdc, app->pen_border);
    HFONT of = (HFONT)SelectObject(hdc, app->font_bold);
    for (int i = 0; i < 3; i++) {
        SetTextColor(hdc, WDI_CLR_ACCENT_DK);
        RECT tr = { pad, sec_y[i], width - pad, sec_y[i] + app->font_h + wdi_s(app, 4) };
        DrawTextW(hdc, app->settings.ui_lang_en ? titles_en[i] : titles_zh[i], -1, &tr, DT_LEFT | DT_VCENTER | DT_SINGLELINE);
        int line_y = sec_y[i] + app->font_h + wdi_s(app, 5);
        MoveToEx(hdc, pad, line_y, NULL);
        LineTo(hdc, width - pad, line_y);
    }
    SelectObject(hdc, app->font_ui);
    SetTextColor(hdc, WDI_CLR_TEXT);
    RECT lr1 = { pad, row1_y, pad + lbl_w - wdi_s(app, 4), row1_y + bh };
    DrawTextW(hdc, wdi_ui_t(app, L"界面语言:", L"UI Lang:"), -1, &lr1, DT_LEFT | DT_VCENTER | DT_SINGLELINE);
    RECT lr2 = { side_by_side ? x2 : pad, row2_y, (side_by_side ? x2 : pad) + lbl_w - wdi_s(app, 4), row2_y + bh };
    DrawTextW(hdc, wdi_ui_t(app, L"报告语言:", L"Report:"), -1, &lr2, DT_LEFT | DT_VCENTER | DT_SINGLELINE);
    SelectObject(hdc, of);
    SelectObject(hdc, op);
}

void wdi_pages_layout_current(WdiApp *app, int rx, int ry, int rw, int rh) {
    int pad = wdi_s(app, 8);
    int gap = wdi_s(app, 6);
    int x = rx + pad;
    int y = ry + app->hdr_h + pad;
    int w = rw - pad * 2;
    int h = rh - app->hdr_h - pad * 2;
    if (w < 120) w = 120;
    if (h < 80) h = 80;
    int bh = app->btn_h;
    int ch = app->font_h + wdi_s(app, 6);

    switch (app->current_page) {
        case PAGE_OVERVIEW:
            MoveWindow(app->hwnd_list1, x, y, w, h, TRUE);
            break;
        case PAGE_RUNTIMES: {
            int cw = wdi_measure_btn_w(app, app->hwnd_btn_clear, 0, 56);
            int sw = w - cw - gap; if (sw > wdi_s(app, 320)) sw = wdi_s(app, 320);
            MoveWindow(app->hwnd_search, x, y, sw, bh, TRUE);
            MoveWindow(app->hwnd_btn_clear, x + sw + gap, y, cw, bh, TRUE);
            MoveWindow(app->hwnd_list1, x, y + bh + gap, w, h - bh - gap, TRUE);
            break;
        }
        case PAGE_DIAGNOSTICS: {
            int cols = (w >= wdi_s(app, 660)) ? 3 : 2;
            int col_w = w / cols;
            int rows = (WDI_CHAPTER_COUNT + cols - 1) / cols;
            for (int i = 0; i < WDI_CHAPTER_COUNT; i++) {
                int c = i % cols, r = i / cols;
                MoveWindow(app->hwnd_ch_chk[i], x + c * col_w, y + r * ch, col_w - gap, ch - 1, TRUE);
            }
            int by = y + rows * ch + gap;
            HWND dbtns[3] = { app->hwnd_btn_act[0], app->hwnd_btn_act[1], app->hwnd_btn_act[2] };
            int bh_used = flow_buttons(app, dbtns, 3, x, by, w, gap);
            int ly = by + bh_used + gap;
            int rem = h - (ly - y) - gap;
            /* Compact error box when 0 errors so ALL 15 chapters show cleanly without scrolling! */
            int dh = (app->snap.error_count == 0) ? (app->font_h * 3 + wdi_s(app, 12)) : (rem * 24 / 100);
            if (dh > rem / 2) dh = rem / 2;
            MoveWindow(app->hwnd_list1, x, ly, w, rem - dh, TRUE);
            MoveWindow(app->hwnd_detail_wrap, x, ly + (rem - dh) + gap, w, dh, TRUE);
            break;
        }
        case PAGE_EVENTS:
        case PAGE_HEALTH:
        case PAGE_DEVICES: {
            int cw = wdi_measure_btn_w(app, app->hwnd_btn_clear, 0, 56);
            int sw = w - cw - gap; if (sw > wdi_s(app, 320)) sw = wdi_s(app, 320);
            MoveWindow(app->hwnd_search, x, y, sw, bh, TRUE);
            MoveWindow(app->hwnd_btn_clear, x + sw + gap, y, cw, bh, TRUE);
            int ly = y + bh + gap;
            int rem = h - bh - gap * 2;
            int lh = rem * 74 / 100;
            MoveWindow(app->hwnd_list1, x, ly, w, lh, TRUE);
            MoveWindow(app->hwnd_detail_wrap, x, ly + lh + gap, w, rem - lh, TRUE);
            break;
        }
        case PAGE_MEMORY: {
            int cx = x, cy = y, cw = wdi_s(app, 228);
            for (int i = 0; i < app->card_count; i++) {
                if (cx + cw > x + w && cx > x) { cx = x; cy += app->card_h + gap; }
                MoveWindow(app->cards[i].hwnd, cx, cy, cw, app->card_h, TRUE);
                RedrawWindow(app->cards[i].hwnd, NULL, NULL, RDW_INVALIDATE | RDW_UPDATENOW);
                cx += cw + gap;
            }
            int dy = app->card_count > 0 ? cy + app->card_h + gap : y;
            MoveWindow(app->hwnd_detail_wrap, x, dy, w, h - (dy - y), TRUE);
            break;
        }
        case PAGE_STORAGE:
        case PAGE_DISPLAYS: {
            if (app->current_page == PAGE_STORAGE) {
                int bw = wdi_measure_btn_w(app, app->hwnd_btn_act[0], 0, 120);
                MoveWindow(app->hwnd_btn_act[0], x + w - bw, ry + (app->hdr_h - bh) / 2, bw, bh, TRUE);
            }
            int cx = x, cy = y, cw = wdi_s(app, 232);
            for (int i = 0; i < app->card_count; i++) {
                if (cx + cw > x + w && cx > x) { cx = x; cy += app->card_h + gap; }
                MoveWindow(app->cards[i].hwnd, cx, cy, cw, app->card_h, TRUE);
                RedrawWindow(app->cards[i].hwnd, NULL, NULL, RDW_INVALIDATE | RDW_UPDATENOW);
                cx += cw + gap;
            }
            int dy = app->card_count > 0 ? cy + app->card_h + gap : y;
            int min_l = (app->current_page == PAGE_DISPLAYS) ? 3 : 4;
            int max_l = (app->current_page == PAGE_DISPLAYS) ? 5 : 7;
            int dh = fit_detail_wrap_height(app, x, dy, w, min_l, max_l);
            MoveWindow(app->hwnd_list1, x, dy + dh + gap, w, h - (dy - y) - dh - gap, TRUE);
            break;
        }
        case PAGE_AUDIO: {
            int cw = wdi_measure_btn_w(app, app->hwnd_btn_clear, 0, 52);
            int b0 = wdi_measure_btn_w(app, app->hwnd_btn_act[0], 0, 70);
            int b1 = wdi_measure_btn_w(app, app->hwnd_btn_act[1], 0, 62);
            int sw = wdi_s(app, 185);
            MoveWindow(app->hwnd_search, x, y, sw, bh, TRUE);
            MoveWindow(app->hwnd_btn_clear, x + sw + gap, y, cw, bh, TRUE);
            MoveWindow(app->hwnd_btn_act[0], x + sw + cw + gap * 2, y, b0, bh, TRUE);
            MoveWindow(app->hwnd_btn_act[1], x + sw + cw + b0 + gap * 3, y, b1, bh, TRUE);
            int chk_x = x + sw + cw + b0 + b1 + gap * 4;
            int chk_y = y;
            int chk_w = (x + w) - chk_x;
            if (chk_w < wdi_s(app, 210)) {
                chk_x = x; chk_y = y + bh + gap; chk_w = w;
            }
            MoveWindow(app->hwnd_chk_opt1, chk_x, chk_y + (bh - ch) / 2, chk_w, ch, TRUE);
            int cy = (chk_y > y ? chk_y + ch : y + bh) + gap;
            int card_w = (w - gap) / 2;
            for (int i = 0; i < app->card_count && i < 2; i++) {
                MoveWindow(app->cards[i].hwnd, x + i * (card_w + gap), cy, card_w, app->card_h, TRUE);
                RedrawWindow(app->cards[i].hwnd, NULL, NULL, RDW_INVALIDATE | RDW_UPDATENOW);
            }
            int ly = cy + app->card_h + gap;
            int dh = app->font_h * 3 + wdi_s(app, 14);
            MoveWindow(app->hwnd_list1, x, ly, w, h - (ly - y) - dh - gap, TRUE);
            MoveWindow(app->hwnd_detail_wrap, x, y + h - dh, w, dh, TRUE);
            break;
        }
        case PAGE_NETWORK: {
            int c1w = wdi_s(app, 260);
            int c2w = wdi_s(app, 185);
            MoveWindow(app->hwnd_chk_opt1, x, y, c1w, ch, TRUE);
            if (c1w + gap + c2w <= w) {
                MoveWindow(app->hwnd_chk_opt2, x + c1w + gap, y, c2w, ch, TRUE);
            } else {
                MoveWindow(app->hwnd_chk_opt2, x, y + ch + 2, c2w, ch, TRUE);
            }
            int cy = (c1w + gap + c2w <= w) ? (y + ch + gap) : (y + ch * 2 + gap);
            int cx = x, cw = wdi_s(app, 232);
            for (int i = 0; i < app->card_count; i++) {
                if (cx + cw > x + w && cx > x) { cx = x; cy += app->card_h + gap; }
                MoveWindow(app->cards[i].hwnd, cx, cy, cw, app->card_h, TRUE);
                RedrawWindow(app->cards[i].hwnd, NULL, NULL, RDW_INVALIDATE | RDW_UPDATENOW);
                cx += cw + gap;
            }
            int dy = app->card_count > 0 ? cy + app->card_h + gap : cy;
            int has_wlan = (app->selected_adapter >= 0 && app->selected_adapter < (int)app->snap.adapter_count &&
                            app->snap.adapters[app->selected_adapter].wlan_ssid[0]);
            int dh = fit_detail_wrap_height(app, x, dy, w, has_wlan ? 6 : 5, 8);
            MoveWindow(app->hwnd_list1, x, dy + dh + gap, w, h - (dy - y) - dh - gap, TRUE);
            break;
        }
        case PAGE_REPORTS: {
            HWND rbtns[4] = { app->hwnd_btn_act[0], app->hwnd_btn_act[1], app->hwnd_btn_act[2], app->hwnd_btn_act[3] };
            int bh_used = flow_buttons(app, rbtns, 4, x, y, w, gap);
            MoveWindow(app->hwnd_detail, x, y + bh_used + gap, w, h - bh_used - gap, TRUE);
            break;
        }
        case PAGE_HISTORY: {
            int cw = wdi_measure_btn_w(app, app->hwnd_btn_clear, 0, 52);
            int sw = wdi_s(app, 210);
            MoveWindow(app->hwnd_search, x, y, sw, bh, TRUE);
            MoveWindow(app->hwnd_btn_clear, x + sw + gap, y, cw, bh, TRUE);
            HWND hbtns[5] = { app->hwnd_btn_act[0], app->hwnd_btn_act[1], app->hwnd_btn_act[2], app->hwnd_btn_act[3], app->hwnd_btn_act[4] };
            int bx = x + sw + cw + gap * 2;
            int bh_used = flow_buttons(app, hbtns, 5, bx, y, (x + w) - bx > wdi_s(app, 200) ? (x + w) - bx : w, gap);
            if ((x + w) - bx <= wdi_s(app, 200))
                bh_used = bh + gap + flow_buttons(app, hbtns, 5, x, y + bh + gap, w, gap);
            MoveWindow(app->hwnd_list1, x, y + bh_used + gap, w, h - bh_used - gap, TRUE);
            break;
        }
        case PAGE_SETTINGS: {
            int px = rx + 1;
            int py = ry + app->hdr_h + 1;
            int pw = rw - 2;
            int ph = rh - app->hdr_h - 2;
            if (pw < 100) pw = 100;
            if (ph < 60) ph = 60;
            MoveWindow(app->hwnd_set_panel, px, py, pw, ph, TRUE);
            /* Use panel CLIENT width (excludes vertical scrollbar!) so right-edge buttons never clip under it! */
            RECT prc; GetClientRect(app->hwnd_set_panel, &prc);
            int inner_w = prc.right > 80 ? prc.right : pw;
            app->set_content_h = settings_section_y(app, inner_w, app->set_scroll_y, NULL);
            wdi_ui_update_settings_scroll(app);
            GetClientRect(app->hwnd_set_panel, &prc);
            if (prc.right != inner_w && prc.right > 80) {
                app->set_content_h = settings_section_y(app, prc.right, app->set_scroll_y, NULL);
                wdi_ui_update_settings_scroll(app);
            }
            InvalidateRect(app->hwnd_set_panel, NULL, TRUE);
            break;
        }
    }
}

void wdi_pages_paint_card(WdiApp *app, int slot, HDC hdc, RECT rc) {
    if (slot < 0 || slot >= app->card_count) return;
    const WdiCardItem *c = &app->cards[slot];
    int cw = rc.right - rc.left;
    int ch = rc.bottom - rc.top;
    if (cw <= 0 || ch <= 0) return;

    /* Atomic offscreen double-buffer — supports both WM_PAINT and WM_PRINTCLIENT (PrintWindow)! */
    HDC mem = CreateCompatibleDC(hdc);
    HBITMAP bmp = mem ? CreateCompatibleBitmap(hdc, cw, ch) : NULL;
    HBITMAP oldbmp = (mem && bmp) ? (HBITMAP)SelectObject(mem, bmp) : NULL;
    HDC td = (mem && bmp) ? mem : hdc;
    RECT trc = { 0, 0, cw, ch };
    if (td == hdc) trc = rc;

    COLORREF fill_c = (c->is_selected == 1) ? WDI_CLR_SEL_BG
                    : (c->is_selected == 2 ? RGB(0xEE, 0xF5, 0xFC) : WDI_CLR_SUBTLE);
    COLORREF brd_c  = (c->is_selected == 1) ? WDI_CLR_ACCENT
                    : (c->is_selected == 2 ? RGB(0xA4, 0xC8, 0xE8) : WDI_CLR_BORDER);
    HBRUSH bg = CreateSolidBrush(fill_c);
    FillRect(td, &trc, bg);
    DeleteObject(bg);
    HPEN pen = CreatePen(PS_SOLID, 1, brd_c);
    HPEN oldp = (HPEN)SelectObject(td, pen);
    HBRUSH oldb = (HBRUSH)SelectObject(td, GetStockObject(NULL_BRUSH));
    Rectangle(td, trc.left, trc.top, trc.right, trc.bottom);
    SelectObject(td, oldb); SelectObject(td, oldp);
    DeleteObject(pen);

    SetBkMode(td, TRANSPARENT);
    int mid = trc.top + ch / 2;
    int text_left = trc.left + wdi_s(app, 8);
    if (c->has_dot) {
        int dsz = wdi_s(app, 7);
        if (dsz < 6) dsz = 6;
        int dx = trc.left + wdi_s(app, 8);
        int dy = trc.top + wdi_s(app, 4) + ((mid + wdi_s(app, 2)) - (trc.top + wdi_s(app, 4)) - dsz) / 2;
        HBRUSH db = CreateSolidBrush(c->dot_color);
        HPEN dp = CreatePen(PS_SOLID, 1, c->dot_color);
        HBRUSH odb = (HBRUSH)SelectObject(td, db);
        HPEN odp = (HPEN)SelectObject(td, dp);
        Ellipse(td, dx, dy, dx + dsz, dy + dsz);
        SelectObject(td, odb); SelectObject(td, odp);
        DeleteObject(db); DeleteObject(dp);
        text_left = dx + dsz + wdi_s(app, 6);
    }
    SetTextColor(td, WDI_CLR_TEXT);
    HFONT oldf = (HFONT)SelectObject(td, app->font_bold);
    RECT r1 = { text_left, trc.top + wdi_s(app, 4), trc.right - wdi_s(app, 8), mid + wdi_s(app, 2) };
    DrawTextW(td, c->line1, -1, &r1, DT_LEFT | DT_SINGLELINE | DT_END_ELLIPSIS | DT_VCENTER);
    SelectObject(td, app->font_small);
    SetTextColor(td, WDI_CLR_TEXT_MUTED);
    RECT r2 = { trc.left + wdi_s(app, 8), mid, trc.right - wdi_s(app, 8), trc.bottom - wdi_s(app, 4) };
    DrawTextW(td, c->line2, -1, &r2, DT_LEFT | DT_SINGLELINE | DT_END_ELLIPSIS | DT_VCENTER);
    SelectObject(td, oldf);

    if (td == mem) {
        BitBlt(hdc, rc.left, rc.top, cw, ch, mem, 0, 0, SRCCOPY);
        SelectObject(mem, oldbmp);
        DeleteObject(bmp);
        DeleteDC(mem);
    }
    GdiFlush();
}

void wdi_pages_draw_card(WdiApp *app, const DRAWITEMSTRUCT *dis) {
    if (!dis) return;
    wdi_pages_paint_card(app, (int)dis->CtlID - IDC_CARD_BASE, dis->hDC, dis->rcItem);
}

void wdi_pages_paint_header(WdiApp *app, HDC hdc, RECT rc_right) {
    RECT hdr = { rc_right.left + 1, rc_right.top + 1, rc_right.right - 1, rc_right.top + app->hdr_h };
    FillRect(hdc, &hdr, app->br_subtle);
    HPEN oldp = (HPEN)SelectObject(hdc, app->pen_border);
    MoveToEx(hdc, hdr.left, hdr.bottom, NULL);
    LineTo(hdc, hdr.right, hdr.bottom);
    SelectObject(hdc, oldp);

    static const wchar_t *TITLES_ZH[PAGE_COUNT] = {
        L"系统概述", L"运行库与工具链", L"诊断扫描中心", L"系统错误事件", L"启动与系统健康",
        L"内存模块", L"PnP 设备管理器", L"存储与 SMART", L"显示器与屏幕", L"音频与外设",
        L"网络与连接", L"报告中心", L"历史记录与对比", L"选项设置"
    };
    static const wchar_t *TITLES_EN[PAGE_COUNT] = {
        L"Summary", L"Runtimes & Toolchains", L"Diagnostics Center", L"Event Logs", L"Startup & Health",
        L"Memory (DIMM)", L"PnP Device Manager", L"Storage & SMART", L"Displays & Monitors", L"Audio & Peripherals",
        L"Network & Connections", L"Reports Center", L"History & Diff", L"Preferences"
    };
    static const int ICO_MAP[PAGE_COUNT] = {
        WDI_ICO_SUMMARY, WDI_ICO_RUNTIME, WDI_ICO_DIAG, WDI_ICO_WARNING, WDI_ICO_HEALTH,
        WDI_ICO_MEMORY, WDI_ICO_DEVICES, WDI_ICO_DISK, WDI_ICO_DISPLAY, WDI_ICO_AUDIO,
        WDI_ICO_NET, WDI_ICO_REPORT, WDI_ICO_HISTORY, WDI_ICO_SETTINGS
    };
    int ico_sz = wdi_s(app, 16);
    DrawIconEx(hdc, hdr.left + wdi_s(app, 8), hdr.top + (app->hdr_h - ico_sz) / 2,
               app->icons.h16[ICO_MAP[app->current_page]], ico_sz, ico_sz, 0, NULL, DI_NORMAL);
    SetBkMode(hdc, TRANSPARENT);
    SetTextColor(hdc, WDI_CLR_TEXT);
    HFONT oldf = (HFONT)SelectObject(hdc, app->font_bold);
    RECT tr = { hdr.left + wdi_s(app, 30), hdr.top, hdr.right - wdi_s(app, 180), hdr.bottom };
    DrawTextW(hdc, app->settings.ui_lang_en ? TITLES_EN[app->current_page] : TITLES_ZH[app->current_page],
              -1, &tr, DT_LEFT | DT_VCENTER | DT_SINGLELINE);
    SelectObject(hdc, oldf);
}

void wdi_pages_on_command(WdiApp *app, WORD id, WORD code, HWND ctrl) {
    (void)ctrl;
    if (app->suppress_notify > 0 && (code == EN_CHANGE || code == EN_UPDATE || code == CBN_SELCHANGE)) return;
    if (id == IDC_EDIT_SEARCH && code == EN_UPDATE) return;
    if (id >= IDC_CARD_BASE && id < IDC_CARD_BASE + app->card_count && code == BN_CLICKED) {
        const WdiCardItem *c = &app->cards[id - IDC_CARD_BASE];
        if (c->page_id == PAGE_STORAGE) app->selected_disk = c->index;
        else if (c->page_id == PAGE_DISPLAYS) app->selected_display = c->index;
        else if (c->page_id == PAGE_MEMORY) app->selected_dimm = c->index;
        else if (c->page_id == PAGE_NETWORK) app->selected_adapter = c->index;
        wdi_ui_switch_page(app, app->current_page);
        return;
    }
    if (id == IDC_EDIT_SEARCH && code == EN_CHANGE) {
        GetWindowTextW(app->hwnd_search, app->search_text, 128);
        wdi_pages_show_current(app);
        wdi_ui_layout(app);
        return;
    }
    if (id == IDC_BTN_CLEAR_SEARCH && code == BN_CLICKED) {
        app->search_text[0] = L'\0';
        app->suppress_notify++;
        SetWindowTextW(app->hwnd_search, L"");
        app->suppress_notify--;
        wdi_pages_show_current(app);
        wdi_ui_layout(app);
        return;
    }
    if (id == IDC_CHK_OPTION1 && code == BN_CLICKED && app->current_page == PAGE_NETWORK) {
        app->net_show_virtual = (SendMessageW(app->hwnd_chk_opt1, BM_GETCHECK, 0, 0) == BST_CHECKED);
        wdi_ui_switch_page(app, PAGE_NETWORK);
        return;
    }
    if (id == IDC_CHK_OPTION2 && code == BN_CLICKED && app->current_page == PAGE_NETWORK) {
        app->net_hide_timewait = (SendMessageW(app->hwnd_chk_opt2, BM_GETCHECK, 0, 0) == BST_CHECKED);
        wdi_ui_switch_page(app, PAGE_NETWORK);
        return;
    }
    if (id == IDC_CHK_OPTION1 && code == BN_CLICKED && app->current_page == PAGE_AUDIO) {
        app->audio_show_inactive = (SendMessageW(app->hwnd_chk_opt1, BM_GETCHECK, 0, 0) == BST_CHECKED);
        wdi_ui_switch_page(app, PAGE_AUDIO);
        return;
    }
    if (app->current_page == PAGE_STORAGE && id == IDC_BTN_ACTION1 && code == BN_CLICKED) {
        app->smart_hex_mode = !app->smart_hex_mode;
        wdi_ui_switch_page(app, PAGE_STORAGE);
        return;
    }
    if (app->current_page == PAGE_DIAGNOSTICS && code == BN_CLICKED) {
        if (id == IDC_BTN_ACTION1) for (int i = 0; i < WDI_CHAPTER_COUNT; i++) SendMessageW(app->hwnd_ch_chk[i], BM_SETCHECK, BST_CHECKED, 0);
        else if (id == IDC_BTN_ACTION2) for (int i = 0; i < WDI_CHAPTER_COUNT; i++) SendMessageW(app->hwnd_ch_chk[i], BM_SETCHECK, BST_UNCHECKED, 0);
        else if (id == IDC_BTN_ACTION3) {
            uint32_t mask = 0;
            for (int i = 0; i < WDI_CHAPTER_COUNT; i++)
                if (SendMessageW(app->hwnd_ch_chk[i], BM_GETCHECK, 0, 0) == BST_CHECKED) mask |= (1u << i);
            if (mask == 0) { MessageBoxW(app->hwnd_main, wdi_ui_t(app, L"请至少勾选一个模块。", L"Select at least one module."), L"Targeted Scan", MB_OK | MB_ICONINFORMATION); return; }
            wdi_ui_start_scan(app, mask, L"TargetedScan");
        }
        return;
    }
    if (app->current_page == PAGE_AUDIO && code == BN_CLICKED && (id == IDC_BTN_ACTION1 || id == IDC_BTN_ACTION2)) {
        int sel = ListView_GetNextItem(app->hwnd_list1, -1, LVNI_SELECTED);
        if (sel >= 0) {
            LVITEMW it; memset(&it, 0, sizeof(it));
            it.mask = LVIF_PARAM; it.iItem = sel;
            if (ListView_GetItem(app->hwnd_list1, &it) && it.lParam >= 0 && (size_t)it.lParam < app->snap.audio_count) {
                const WdiAudioItem *a = &app->snap.audio[(size_t)it.lParam];
                if (id == IDC_BTN_ACTION1) wdi_ui_copy_clipboard(app->hwnd_main, a->name);
                else wdi_ui_copy_clipboard(app->hwnd_main, a->endpoint_id[0] ? a->endpoint_id : a->driver_or_ctrl);
            }
        }
        return;
    }
    if (app->current_page == PAGE_REPORTS) {
        if (id == IDC_BTN_ACTION1 && app->snap.last_report_path[0])
            ShellExecuteW(app->hwnd_main, L"open", app->snap.last_report_path, NULL, NULL, SW_SHOW);
        else if (id == IDC_BTN_ACTION2) {
            wchar_t err[256] = L"";
            if (wdi_save_shareable_report(&app->snap, &app->settings, err)) {
                wdi_ui_set_status(app, wdi_ui_t(app, L"已导出独立脱敏分享副本", L"Shareable redacted copy exported"), 100);
                ShellExecuteW(app->hwnd_main, L"open", app->snap.last_share_path, NULL, NULL, SW_SHOW);
            } else MessageBoxW(app->hwnd_main, err, L"Export Error", MB_OK | MB_ICONWARNING);
        } else if (id == IDC_BTN_ACTION3) {
            wdi_dlg_import_report(app);
        } else if (id == IDC_BTN_ACTION4) {
            if (app->snap.last_report_sha256[0]) {
                wdi_ui_copy_clipboard(app->hwnd_main, app->snap.last_report_sha256);
                wdi_ui_set_status(app, wdi_ui_t(app, L"已复制原始报告 SHA-256", L"Copied raw report SHA-256"), app->progress_pct);
            }
        }
        return;
    }
    if (app->current_page == PAGE_HISTORY) {
        if (id == IDC_BTN_ACTION1) wdi_ui_refresh_history(app, 1);
        else if (id == IDC_BTN_ACTION4) wdi_dlg_compare_reports(app);
        else {
            int sel = ListView_GetNextItem(app->hwnd_list1, -1, LVNI_SELECTED);
            if (sel < 0) return;
            wchar_t fn[MAX_PATH]; lv_get_cell(app->hwnd_list1, sel, 0, fn, MAX_PATH);
            wchar_t full[MAX_PATH]; _snwprintf(full, MAX_PATH, L"%s\\Reports\\%s", app->settings.portable_root, fn);
            if (id == IDC_BTN_ACTION2) {
                HANDLE h = INVALID_HANDLE_VALUE; wchar_t err[256] = L"";
                if (wdi_safe_open_read_file_in_root(app->settings.portable_root, full, &h, err, 256)) {
                    CloseHandle(h);
                    ShellExecuteW(app->hwnd_main, L"open", full, NULL, NULL, SW_SHOW);
                } else MessageBoxW(app->hwnd_main, err, L"Security Block", MB_OK | MB_ICONWARNING);
            } else if (id == IDC_BTN_ACTION3) {
                /* Read directly from validated open handle — zero close-then-reopen TOCTOU! */
                wchar_t *txt = NULL; size_t len = 0; DWORD e = 0;
                HANDLE h = INVALID_HANDLE_VALUE; wchar_t err[256] = L"";
                if (wdi_safe_open_read_file_in_root(app->settings.portable_root, full, &h, err, 256)) {
                    int rok = wdi_read_text_file_from_handle(h, &txt, &len, &e);
                    CloseHandle(h);
                    if (rok && txt) {
                        if (app->snap.imported_text) free(app->snap.imported_text);
                        app->snap.imported_text = txt; app->snap.is_imported_report = 1;
                        wdi_wcopy(app->snap.last_report_path, MAX_PATH, full);
                        app->has_snap = 1;
                        wdi_ui_update_badge(app);
                        wdi_ui_switch_page(app, PAGE_REPORTS);
                    } else {
                        wdi_format_win32_error(e, app->settings.ui_lang_en, err, 256);
                        MessageBoxW(app->hwnd_main, err, wdi_ui_t(app, L"读取报告失败", L"Read Error"), MB_OK | MB_ICONWARNING);
                    }
                } else MessageBoxW(app->hwnd_main, err, L"Security Block", MB_OK | MB_ICONWARNING);
            } else if (id == IDC_BTN_ACTION5) {
                if (MessageBoxW(app->hwnd_main, fn, wdi_ui_t(app, L"确认删除此历史报告？", L"Delete this history report?"), MB_YESNO | MB_ICONQUESTION) == IDYES) {
                    wchar_t err[256] = L"";
                    if (wdi_safe_delete_file_in_root(app->settings.portable_root, full, err, 256))
                        wdi_ui_refresh_history(app, 1);
                    else MessageBoxW(app->hwnd_main, err, L"Delete Blocked", MB_OK | MB_ICONWARNING);
                }
            }
        }
        return;
    }
    if (app->current_page == PAGE_SETTINGS) {
        if (id == IDC_SET_BTN_UNREDACTED) {
            for (int i = 0; i < 6; i++) SendMessageW(app->hwnd_set_red[i], BM_SETCHECK, BST_UNCHECKED, 0);
            wdi_ui_set_status(app, wdi_ui_t(app, L"已切换为全量无脱敏模式（点击「保存便携设置」生效）", L"Unredacted mode selected (click Save Settings)"), 0);
        } else if (id == IDC_SET_BTN_RESTORE_RED) {
            for (int i = 0; i < 6; i++) SendMessageW(app->hwnd_set_red[i], BM_SETCHECK, BST_CHECKED, 0);
        } else if (id == IDC_SET_BTN_BROWSE_DIR) {
            wchar_t dir[MAX_PATH];
            if (wdi_dlg_browse_folder(app->hwnd_main, wdi_ui_t(app, L"选择便携数据根目录", L"Choose Portable Data Root"), dir))
                SetWindowTextW(app->hwnd_set_edit_root, dir);
        } else if (id == IDC_SET_BTN_RESET_DIR) {
            SetWindowTextW(app->hwnd_set_edit_root, app->exe_dir);
        } else if (id == IDC_SET_BTN_SAVE) {
            int new_en = (SendMessageW(app->hwnd_set_uicombo, CB_GETCURSEL, 0, 0) == 1);
            int new_rl = (int)SendMessageW(app->hwnd_set_repcombo, CB_GETCURSEL, 0, 0);
            app->settings.ui_lang_en = new_en;
            if (new_rl >= 0 && new_rl <= 2) app->settings.report_lang = new_rl;
            app->settings.auto_elevate = (SendMessageW(app->hwnd_set_autoelev, BM_GETCHECK, 0, 0) == BST_CHECKED);
            app->settings.redact_hostname = (SendMessageW(app->hwnd_set_red[0], BM_GETCHECK, 0, 0) == BST_CHECKED);
            app->settings.redact_paths    = (SendMessageW(app->hwnd_set_red[1], BM_GETCHECK, 0, 0) == BST_CHECKED);
            app->settings.redact_serials  = (SendMessageW(app->hwnd_set_red[2], BM_GETCHECK, 0, 0) == BST_CHECKED);
            app->settings.redact_mac      = (SendMessageW(app->hwnd_set_red[3], BM_GETCHECK, 0, 0) == BST_CHECKED);
            app->settings.redact_ipv4     = (SendMessageW(app->hwnd_set_red[4], BM_GETCHECK, 0, 0) == BST_CHECKED);
            app->settings.redact_pnp      = (SendMessageW(app->hwnd_set_red[5], BM_GETCHECK, 0, 0) == BST_CHECKED);
            GetWindowTextW(app->hwnd_set_edit_root, app->settings.portable_root, MAX_PATH);
            if (!wdi_settings_save(&app->settings, app->exe_dir)) {
                wdi_ui_set_status(app, wdi_ui_t(app, L"保存失败：目录不可写或检测到不安全的 ReparsePoint", L"Save failed: unwritable path or unsafe ReparsePoint"), 0);
                MessageBoxW(app->hwnd_main,
                            wdi_ui_t(app, L"保存便携设置失败，请检查便携根目录是否可写且不包含越界链接。",
                                          L"Failed to save portable settings. Check directory permissions and links."),
                            L"Settings", MB_OK | MB_ICONWARNING);
            } else {
                wdi_ui_rebuild_menu(app);
                wdi_ui_rebuild_tree(app);
                wdi_ui_update_toolbar_texts(app);
                wdi_ui_switch_page(app, PAGE_SETTINGS);
                wdi_ui_set_status(app, wdi_ui_t(app, L"便携设置已保存（重启后仍保留）", L"Portable settings saved"), 0);
            }
        } else if (id == IDC_SET_BTN_ELEVATE) {
            wchar_t self[MAX_PATH]; GetModuleFileNameW(NULL, self, MAX_PATH);
            ShellExecuteW(app->hwnd_main, L"runas", self, NULL, app->exe_dir, SW_SHOW);
        }
    }
}

void wdi_pages_on_list_select(WdiApp *app, HWND hwnd_list, int row) {
    if (hwnd_list != app->hwnd_list1 || row < 0) return;
    if (app->current_page == PAGE_DEVICES) {
        wchar_t name[160], cls[64], mfr[96], drv[64], code[24], id[220];
        lv_get_cell(hwnd_list, row, 0, name, 160);
        lv_get_cell(hwnd_list, row, 1, cls, 64);
        lv_get_cell(hwnd_list, row, 2, mfr, 96);
        lv_get_cell(hwnd_list, row, 3, drv, 64);
        lv_get_cell(hwnd_list, row, 4, code, 24);
        lv_get_cell(hwnd_list, row, 5, id, 220);
        wchar_t buf[1024];
        _snwprintf(buf, 1024, L"Device: %s   |   Class: %s   |   Problem: %s\r\nManufacturer: %s   |   Driver: %s\r\nInstance ID: %s",
                   name, cls, code, mfr, drv, id);
        wdi_ui_set_detail_text(app, buf);
    } else if (app->current_page == PAGE_HEALTH || app->current_page == PAGE_EVENTS) {
        wchar_t c0[128], c1[160], c2[64], c3[512], c4[160];
        lv_get_cell(hwnd_list, row, 0, c0, 128);
        lv_get_cell(hwnd_list, row, 1, c1, 160);
        lv_get_cell(hwnd_list, row, 2, c2, 64);
        lv_get_cell(hwnd_list, row, 3, c3, 512);
        lv_get_cell(hwnd_list, row, 4, c4, 160);
        wchar_t c5[512] = L"";
        if (app->current_page == PAGE_EVENTS) lv_get_cell(hwnd_list, row, 5, c5, 512);
        wchar_t buf[1200];
        _snwprintf(buf, 1200, L"[%s] %s (%s)\r\nSource: %s\r\n%s\r\n%s", c0, c1, c2, c4, c3, c5);
        wdi_ui_set_detail_text(app, buf);
    } else if (app->current_page == PAGE_AUDIO) {
        LVITEMW it; memset(&it, 0, sizeof(it));
        it.mask = LVIF_PARAM; it.iItem = row;
        if (ListView_GetItem(hwnd_list, &it) && it.lParam >= 0 && (size_t)it.lParam < app->snap.audio_count) {
            const WdiAudioItem *a = &app->snap.audio[(size_t)it.lParam];
            wchar_t buf[1024];
            _snwprintf(buf, 1024, L"%s  [%s \x00B7 %s]\r\nEndpointId: %s\r\nFormat: %s  |  FormFactor: %s  |  Driver/Source: %s",
                       a->name, a->direction, a->state,
                       a->endpoint_id[0] ? a->endpoint_id : L"-",
                       a->format_text[0] ? a->format_text : L"-",
                       a->form_factor[0] ? a->form_factor : (a->bus[0] ? a->bus : L"-"),
                       a->driver_or_ctrl[0] ? a->driver_or_ctrl : L"-");
            wdi_ui_set_detail_text(app, buf);
        }
    }
}

void wdi_pages_on_list_dblclick(WdiApp *app, HWND hwnd_list, int row) {
    if (hwnd_list != app->hwnd_list1 || row < 0) return;
    if (app->current_page == PAGE_OVERVIEW) {
        static const int ROW_PAGES[] = { PAGE_OVERVIEW, PAGE_OVERVIEW, PAGE_OVERVIEW, PAGE_MEMORY, PAGE_OVERVIEW, PAGE_STORAGE, PAGE_DISPLAYS, PAGE_NETWORK, PAGE_SETTINGS, PAGE_RUNTIMES, PAGE_EVENTS };
        if (row < 11 && ROW_PAGES[row] != PAGE_OVERVIEW) wdi_ui_switch_page(app, ROW_PAGES[row]);
        return;
    }
    if (app->current_page == PAGE_EVENTS || app->current_page == PAGE_HEALTH || app->current_page == PAGE_DEVICES || app->current_page == PAGE_AUDIO) {
        wchar_t txt[1500];
        GetWindowTextW(app->hwnd_detail_wrap, txt, 1500);
        wdi_dlg_text_viewer(app, wdi_ui_t(app, L"完整详情", L"Full Details"), txt);
    }
}
