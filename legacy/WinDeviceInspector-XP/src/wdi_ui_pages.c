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

static void lv_add_col(HWND lv, int idx, const wchar_t *text, int width) {
    LVCOLUMNW col; memset(&col, 0, sizeof(col));
    col.mask = LVCF_TEXT | LVCF_WIDTH | LVCF_SUBITEM;
    col.pszText = (LPWSTR)text;
    col.cx = width;
    col.iSubItem = idx;
    ListView_InsertColumn(lv, idx, &col);
}

static int lv_add_row(HWND lv, int row, int img_idx, const wchar_t *c0) {
    LVITEMW it; memset(&it, 0, sizeof(it));
    it.mask = LVIF_TEXT | (img_idx >= 0 ? LVIF_IMAGE : 0);
    it.iItem = row;
    it.iSubItem = 0;
    it.pszText = (LPWSTR)(c0 ? c0 : L"");
    it.iImage = img_idx;
    return ListView_InsertItem(lv, &it);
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

static void add_card(WdiApp *app, int page_id, int idx, int selected, const wchar_t *l1, const wchar_t *l2) {
    if (app->card_count >= WDI_MAX_CARDS) return;
    int slot = app->card_count;
    HWND hw = CreateWindowExW(0, L"BUTTON", l1,
                              WS_CHILD | WS_VISIBLE | BS_OWNERDRAW | WS_TABSTOP,
                              0, 0, 180, 48, app->hwnd_main,
                              (HMENU)(INT_PTR)(IDC_CARD_BASE + slot), app->hinst, NULL);
    WdiCardItem *c = &app->cards[slot];
    c->hwnd = hw;
    c->page_id = page_id;
    c->index = idx;
    c->is_selected = selected;
    wdi_wcopy(c->line1, 128, l1);
    wdi_wcopy(c->line2, 128, l2);
    app->card_count++;
}

void wdi_pages_hide_all(WdiApp *app) {
    wdi_pages_clear_cards(app);
    HWND controls[] = {
        app->hwnd_list1, app->hwnd_list2, app->hwnd_search, app->hwnd_btn_clear,
        app->hwnd_detail, app->hwnd_chk_opt1,
        app->hwnd_btn_act[0], app->hwnd_btn_act[1], app->hwnd_btn_act[2],
        app->hwnd_btn_act[3], app->hwnd_btn_act[4], app->hwnd_btn_act[5],
        app->hwnd_set_uicombo, app->hwnd_set_repcombo, app->hwnd_set_autoelev,
        app->hwnd_set_btn_unred, app->hwnd_set_btn_restred,
        app->hwnd_set_edit_root, app->hwnd_set_btn_browse, app->hwnd_set_btn_reset,
        app->hwnd_set_btn_save, app->hwnd_set_btn_elev,
        app->hwnd_set_lbl_rep, app->hwnd_set_lbl_ini
    };
    for (size_t i = 0; i < sizeof(controls) / sizeof(controls[0]); i++) {
        if (controls[i]) ShowWindow(controls[i], SW_HIDE);
    }
    for (int i = 0; i < WDI_CHAPTER_COUNT; i++) {
        if (app->hwnd_ch_chk[i]) ShowWindow(app->hwnd_ch_chk[i], SW_HIDE);
    }
    for (int i = 0; i < 7; i++) {
        if (app->hwnd_set_red[i]) ShowWindow(app->hwnd_set_red[i], SW_HIDE);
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
    lv_add_col(app->hwnd_list1, 0, wdi_ui_t(app, L"项目", L"Field"), 220);
    lv_add_col(app->hwnd_list1, 1, wdi_ui_t(app, L"描述 / 检测值", L"Value"), 660);
    show_ctl(app->hwnd_list1, NULL);

    if (!app->has_snap) {
        int r = lv_add_row(app->hwnd_list1, 0, WDI_ICO_SUMMARY, wdi_ui_t(app, L"状态", L"Status"));
        lv_set_cell(app->hwnd_list1, r, 1, wdi_ui_t(app, L"尚未执行设备扫描 — 请点击工具栏「全面扫描」或「专项扫描」", L"Not scanned yet — click Full Scan or Targeted Scan on toolbar."));
        return;
    }

    const WdiSnapshot *s = &app->snap;
    wchar_t v[512];
    int r = 0;

    _snwprintf(v, 512, L"%s · %s (Build %lu.%lu, %s)", s->basic.computer_name, s->basic.os_product,
               (unsigned long)s->basic.os_build, (unsigned long)s->basic.os_ubr, s->basic.os_arch);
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
                   vb[0] ? L" · " : L"", vb, (unsigned)s->gpu_count, en ? L"adapters" : L"个显示适配器");
    } else wdi_wcopy(v, 512, L"-");
    r = lv_add_row(app->hwnd_list1, r, WDI_ICO_GPU, wdi_ui_t(app, L"图形处理器 (GPU)", L"Graphics (GPU)"));
    lv_set_cell(app->hwnd_list1, r++, 1, v);

    wchar_t rt[48]; wdi_fmt_bytes(s->basic.ram_total_bytes, rt, 48);
    _snwprintf(v, 512, L"%s (%u DIMMs, %lu%% %s)", rt, (unsigned)s->dimm_count,
               (unsigned long)s->basic.mem_load_percent, en ? L"used" : L"已用");
    r = lv_add_row(app->hwnd_list1, r, WDI_ICO_MEMORY, wdi_ui_t(app, L"内存 (RAM)", L"Memory (RAM)"));
    lv_set_cell(app->hwnd_list1, r++, 1, v);

    _snwprintf(v, 512, L"%s %s · BIOS %s (%s)", s->basic.mobo_vendor, s->basic.mobo_product,
               s->basic.bios_version, s->basic.firmware_mode);
    r = lv_add_row(app->hwnd_list1, r, WDI_ICO_DEVICES, wdi_ui_t(app, L"主板与 BIOS", L"Motherboard & BIOS"));
    lv_set_cell(app->hwnd_list1, r++, 1, v);

    _snwprintf(v, 512, en ? L"%u disk(s) · %u volume(s)" : L"%u 块物理磁盘 · %u 个卷",
               (unsigned)s->disk_count, (unsigned)s->vol_count);
    r = lv_add_row(app->hwnd_list1, r, WDI_ICO_DISK, wdi_ui_t(app, L"存储设备", L"Storage"));
    lv_set_cell(app->hwnd_list1, r++, 1, v);

    _snwprintf(v, 512, en ? L"%u display(s) · %u audio item(s)" : L"%u 台已连接显示器 · %u 个音频设备/端点",
               (unsigned)s->display_count, (unsigned)s->audio_count);
    r = lv_add_row(app->hwnd_list1, r, WDI_ICO_DISPLAY, wdi_ui_t(app, L"显示器 / 音频", L"Display / Audio"));
    lv_set_cell(app->hwnd_list1, r++, 1, v);

    _snwprintf(v, 512, en ? L"%u adapter(s) · %u TCP/UDP port(s)" : L"%u 张网卡/接口 · %u 条活跃连接/端口",
               (unsigned)s->adapter_count, (unsigned)s->conn_count);
    r = lv_add_row(app->hwnd_list1, r, WDI_ICO_NET, wdi_ui_t(app, L"网络与连接", L"Network & Links"));
    lv_set_cell(app->hwnd_list1, r++, 1, v);

    _snwprintf(v, 512, L"AC/DC=%s · Battery=%s · UAC=%s · HVCI=%s",
               s->power_ac_dc, s->battery_presence,
               s->uac_enabled == 1 ? L"On" : (s->uac_enabled == 0 ? L"Off" : L"Unsupported"),
               s->hvci_state == 1 ? L"On" : (s->hvci_state == 0 ? L"Off" : L"Unavailable"));
    r = lv_add_row(app->hwnd_list1, r, WDI_ICO_HEALTH, wdi_ui_t(app, L"电源 / 安全", L"Power / Security"));
    lv_set_cell(app->hwnd_list1, r++, 1, v);

    _snwprintf(v, 512, en ? L"%u runtimes/tools · %u health/startup items" : L"已检出 %u 项运行库与工具 · %u 项启动/服务记录",
               (unsigned)s->runtime_count, (unsigned)s->health_count);
    r = lv_add_row(app->hwnd_list1, r, WDI_ICO_RUNTIME, wdi_ui_t(app, L"运行库与工具链", L"Runtimes & Toolchains"));
    lv_set_cell(app->hwnd_list1, r++, 1, v);

    _snwprintf(v, 512, L"Minidump=%d (%s) · WER=%d (%s) · Events=%u",
               s->minidump_count, wdi_status_name(s->minidump_status, en),
               s->wer_count, wdi_status_name(s->wer_status, en), (unsigned)s->event_count);
    r = lv_add_row(app->hwnd_list1, r, WDI_ICO_WARNING, wdi_ui_t(app, L"错误事件与蓝屏转储", L"Events & Crash Dumps"));
    lv_set_cell(app->hwnd_list1, r, 1, v);
}

static void fill_runtimes(WdiApp *app) {
    show_ctl(app->hwnd_search, app->search_text);
    show_ctl(app->hwnd_btn_clear, wdi_ui_t(app, L"清除", L"Clear"));
    show_ctl(app->hwnd_list1, NULL);
    ListView_SetImageList(app->hwnd_list1, NULL, LVSIL_SMALL);
    lv_clear_all(app->hwnd_list1);
    lv_add_col(app->hwnd_list1, 0, wdi_ui_t(app, L"分类", L"Category"), 110);
    lv_add_col(app->hwnd_list1, 1, wdi_ui_t(app, L"名称", L"Name"), 250);
    lv_add_col(app->hwnd_list1, 2, wdi_ui_t(app, L"版本", L"Version"), 130);
    lv_add_col(app->hwnd_list1, 3, wdi_ui_t(app, L"架构", L"Arch"), 65);
    lv_add_col(app->hwnd_list1, 4, wdi_ui_t(app, L"安装/参考日期", L"Date"), 130);
    lv_add_col(app->hwnd_list1, 5, wdi_ui_t(app, L"日期来源", L"DateSource"), 145);
    lv_add_col(app->hwnd_list1, 6, wdi_ui_t(app, L"路径", L"Location"), 220);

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
    show_ctl(app->hwnd_detail, NULL);

    ListView_SetImageList(app->hwnd_list1, NULL, LVSIL_SMALL);
    lv_clear_all(app->hwnd_list1);
    lv_add_col(app->hwnd_list1, 0, wdi_ui_t(app, L"章", L"Ch"), 45);
    lv_add_col(app->hwnd_list1, 1, wdi_ui_t(app, L"模块名称", L"Module"), 210);
    lv_add_col(app->hwnd_list1, 2, wdi_ui_t(app, L"状态(八态)", L"Status"), 120);
    lv_add_col(app->hwnd_list1, 3, wdi_ui_t(app, L"耗时(ms)", L"Ms"), 75);
    lv_add_col(app->hwnd_list1, 4, wdi_ui_t(app, L"数据来源", L"Source"), 340);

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
        wdi_sb_append(&eb, wdi_ui_t(app, L"暂无采集错误记录。单击上方模块行查看说明。", L"No collection errors. Click a module row above for details."));
    } else {
        for (size_t i = 0; i < app->snap.error_count; i++) {
            wdi_sb_appendf(&eb, L"[%s] (%s): %s\r\n", app->snap.errors[i].code, app->snap.errors[i].source, app->snap.errors[i].message);
        }
    }
    SetWindowTextW(app->hwnd_detail, wdi_sb_cstr(&eb));
    wdi_sb_free(&eb);
}

static void fill_events(WdiApp *app) {
    show_ctl(app->hwnd_search, app->search_text);
    show_ctl(app->hwnd_btn_clear, wdi_ui_t(app, L"清除", L"Clear"));
    show_ctl(app->hwnd_list1, NULL);
    show_ctl(app->hwnd_detail, NULL);
    ListView_SetImageList(app->hwnd_list1, NULL, LVSIL_SMALL);
    lv_clear_all(app->hwnd_list1);
    lv_add_col(app->hwnd_list1, 0, wdi_ui_t(app, L"主题", L"Topic"), 105);
    lv_add_col(app->hwnd_list1, 1, wdi_ui_t(app, L"时间", L"Time"), 135);
    lv_add_col(app->hwnd_list1, 2, wdi_ui_t(app, L"级别", L"Level"), 75);
    lv_add_col(app->hwnd_list1, 3, L"EventID", 65);
    lv_add_col(app->hwnd_list1, 4, wdi_ui_t(app, L"来源", L"Provider"), 160);
    lv_add_col(app->hwnd_list1, 5, wdi_ui_t(app, L"摘要（双击弹窗展开）", L"Summary (dbl-click to expand)"), 360);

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
               wdi_ui_t(app, L"双击任意事件行可弹窗查看完整信息。", L"Double-click any event row to inspect full details."));
    SetWindowTextW(app->hwnd_detail, summary);
}

static void fill_health(WdiApp *app) {
    show_ctl(app->hwnd_search, app->search_text);
    show_ctl(app->hwnd_btn_clear, wdi_ui_t(app, L"清除", L"Clear"));
    show_ctl(app->hwnd_list1, NULL);
    show_ctl(app->hwnd_detail, NULL);
    ListView_SetImageList(app->hwnd_list1, NULL, LVSIL_SMALL);
    lv_clear_all(app->hwnd_list1);
    lv_add_col(app->hwnd_list1, 0, wdi_ui_t(app, L"类别", L"Category"), 115);
    lv_add_col(app->hwnd_list1, 1, wdi_ui_t(app, L"名称", L"Name"), 180);
    lv_add_col(app->hwnd_list1, 2, wdi_ui_t(app, L"状态", L"Status"), 95);
    lv_add_col(app->hwnd_list1, 3, wdi_ui_t(app, L"摘要（选中下方展开）", L"Summary"), 380);
    lv_add_col(app->hwnd_list1, 4, wdi_ui_t(app, L"数据来源", L"Source"), 150);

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
    SetWindowTextW(app->hwnd_detail, wdi_ui_t(app, L"选中任意行查看完整命令/路径/退出码。", L"Select any row to expand full command, path, or exit code."));
}

static void fill_memory(WdiApp *app) {
    if (app->selected_dimm >= (int)app->snap.dimm_count) app->selected_dimm = 0;
    for (size_t i = 0; i < app->snap.dimm_count; i++) {
        const WdiDimmInfo *d = &app->snap.dimms[i];
        wchar_t sz[48], l1[128], l2[128];
        wdi_fmt_bytes(d->capacity_bytes, sz, 48);
        _snwprintf(l1, 128, L"%s · %s", d->slot[0] ? d->slot : L"DIMM", sz);
        _snwprintf(l2, 128, L"%s · %lu MHz", d->type_name, (unsigned long)d->speed_mhz);
        add_card(app, PAGE_MEMORY, (int)i, (int)i == app->selected_dimm, l1, l2);
    }
    show_ctl(app->hwnd_detail, NULL);
    WdiStrBuf b; wdi_sb_init(&b);
    wchar_t rt[48], ra[48];
    wdi_fmt_bytes(app->snap.basic.ram_total_bytes, rt, 48);
    wdi_fmt_bytes(app->snap.basic.ram_avail_bytes, ra, 48);
    wdi_sb_appendf(&b, L"Total Physical RAM: %s   |   Available: %s   |   Load: %lu%%\r\n",
                   rt, ra, (unsigned long)app->snap.basic.mem_load_percent);
    wdi_sb_append(&b, L"--------------------------------------------------------------------------------\r\n");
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
    SetWindowTextW(app->hwnd_detail, wdi_sb_cstr(&b));
    wdi_sb_free(&b);
}

static void fill_devices(WdiApp *app) {
    show_ctl(app->hwnd_search, app->search_text);
    show_ctl(app->hwnd_btn_clear, wdi_ui_t(app, L"清除", L"Clear"));
    show_ctl(app->hwnd_list1, NULL);
    show_ctl(app->hwnd_detail, NULL);
    ListView_SetImageList(app->hwnd_list1, NULL, LVSIL_SMALL);
    lv_clear_all(app->hwnd_list1);
    lv_add_col(app->hwnd_list1, 0, wdi_ui_t(app, L"设备名称", L"Device Name"), 240);
    lv_add_col(app->hwnd_list1, 1, wdi_ui_t(app, L"类别", L"Class"), 100);
    lv_add_col(app->hwnd_list1, 2, wdi_ui_t(app, L"厂商", L"Vendor"), 130);
    lv_add_col(app->hwnd_list1, 3, wdi_ui_t(app, L"驱动版本", L"Driver"), 110);
    lv_add_col(app->hwnd_list1, 4, wdi_ui_t(app, L"问题码", L"Code"), 65);
    lv_add_col(app->hwnd_list1, 5, wdi_ui_t(app, L"设备实例 ID", L"Instance ID"), 260);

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
    SetWindowTextW(app->hwnd_detail, wdi_ui_t(app, L"单击任意设备行查看完整实例路径、硬件 ID、INF 和服务。", L"Click any device row to view Instance Path, Hardware ID, INF, and Service."));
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
            _snwprintf(l1, 128, L"● 良好(%d%%) %d°C", dk->health_pct, dk->temp_c);
        else if (dk->has_temp)
            _snwprintf(l1, 128, L"● Disk %d · %d°C", dk->disk_number, dk->temp_c);
        else
            _snwprintf(l1, 128, L"● Disk %d (%s)", dk->disk_number, dk->bus_type);
        _snwprintf(l2, 128, L"%s  %s", dk->drive_letters[0] ? dk->drive_letters : L"-", dk->model);
        add_card(app, PAGE_STORAGE, (int)i, (int)i == app->selected_disk, l1, l2);
    }
    show_ctl(app->hwnd_detail, NULL);
    show_ctl(app->hwnd_list1, NULL);

    ListView_SetImageList(app->hwnd_list1, NULL, LVSIL_SMALL);
    lv_clear_all(app->hwnd_list1);
    lv_add_col(app->hwnd_list1, 0, L"ID", 45);
    lv_add_col(app->hwnd_list1, 1, wdi_ui_t(app, L"属性名称 (Attribute)", L"Attribute"), 240);
    lv_add_col(app->hwnd_list1, 2, wdi_ui_t(app, L"当前", L"Cur"), 55);
    lv_add_col(app->hwnd_list1, 3, wdi_ui_t(app, L"最差", L"Worst"), 55);
    lv_add_col(app->hwnd_list1, 4, wdi_ui_t(app, L"原始值 (Raw)", L"Raw Value"), 170);
    lv_add_col(app->hwnd_list1, 5, wdi_ui_t(app, L"参考标准 (Reference)", L"Reference"), 230);
    lv_add_col(app->hwnd_list1, 6, wdi_ui_t(app, L"状态", L"State"), 75);

    if (app->snap.disk_count == 0) {
        SetWindowTextW(app->hwnd_detail, wdi_ui_t(app, L"未枚举到物理磁盘（请尝试以管理员身份运行或点击全面扫描）。", L"No physical disks enumerated (try running as Administrator or Full Scan)."));
        return;
    }

    const WdiDiskInfo *dk = &app->snap.disks[app->selected_disk];
    wchar_t sz[48]; wdi_fmt_bytes(dk->size_bytes, sz, 48);
    WdiStrBuf b; wdi_sb_init(&b);
    wdi_sb_appendf(&b, L"%s  :  %s\r\n", dk->model, sz);
    wdi_sb_appendf(&b, L"Firmware: %-18s  Health: %s  Temp: %s\r\n",
                   dk->firmware[0] ? dk->firmware : L"-",
                   dk->has_health ? L"OK" : L"-",
                   dk->has_temp ? L"OK" : L"-");
    wdi_sb_appendf(&b, L"Serial:   %-18s  Bus: %-8s  Part: %-6s  Letters: %s\r\n",
                   dk->serial[0] ? dk->serial : L"-", dk->bus_type, dk->partition_style,
                   dk->drive_letters[0] ? dk->drive_letters : L"-");
    wdi_sb_appendf(&b, L"SMART Source: %s (%s)   |   POH: %I64u h   |   Cycles: %I64u\r\n",
                   dk->smart_source, wdi_status_name(dk->smart_status, app->settings.ui_lang_en),
                   dk->power_on_hours, dk->power_cycles);
    if (app->snap.vol_count > 0) {
        wdi_sb_append(&b, L"Volumes: ");
        for (size_t vi = 0; vi < app->snap.vol_count; vi++) {
            const WdiVolumeInfo *vol = &app->snap.volumes[vi];
            wdi_sb_appendf(&b, L"%s%s(%s,%s)", vi ? L" · " : L"", vol->drive_letter,
                           vol->fs_name[0] ? vol->fs_name : L"?",
                           vol->is_dirty == 1 ? L"DIRTY" : (vol->is_dirty == 0 ? L"Clean" : L"Unknown"));
        }
    }
    SetWindowTextW(app->hwnd_detail, wdi_sb_cstr(&b));
    wdi_sb_free(&b);

    for (size_t j = 0; j < dk->attr_count; j++) {
        const WdiSmartAttr *a = &dk->attrs[j];
        wchar_t idh[12], cb[16], wb[16], rb[80];
        _snwprintf(idh, 12, L"%02X", a->id);
        _snwprintf(cb, 16, a->has_cur_worst_thr ? L"%u" : L"-", a->cur);
        _snwprintf(wb, 16, a->has_cur_worst_thr ? L"%u" : L"-", a->worst);
        if (app->smart_hex_mode) _snwprintf(rb, 80, L"0x%I64X", (unsigned long long)a->raw);
        else wdi_wcopy(rb, 80, a->raw_text);
        int r = lv_add_row(app->hwnd_list1, (int)j, -1, idh);
        lv_set_cell(app->hwnd_list1, r, 1, a->name);
        lv_set_cell(app->hwnd_list1, r, 2, cb);
        lv_set_cell(app->hwnd_list1, r, 3, wb);
        lv_set_cell(app->hwnd_list1, r, 4, rb);
        lv_set_cell(app->hwnd_list1, r, 5, a->reference);
        lv_set_cell(app->hwnd_list1, r, 6, a->status);
    }
}

static void fill_displays(WdiApp *app) {
    if (app->selected_display >= (int)app->snap.display_count) app->selected_display = 0;
    for (size_t i = 0; i < app->snap.display_count; i++) {
        const WdiDisplayInfo *d = &app->snap.displays[i];
        wchar_t l1[128], l2[128];
        _snwprintf(l1, 128, L"%s %u: %s%s", wdi_ui_t(app, L"显示器", L"Display"), (unsigned)(i + 1),
                   d->monitor_name, d->is_primary ? wdi_ui_t(app, L" (主)", L" (Main)") : L"");
        _snwprintf(l2, 128, L"%dx%d, %d Hz · %d%%", d->width_px, d->height_px, d->refresh_hz,
                   d->scale_pct > 0 ? d->scale_pct : 100);
        add_card(app, PAGE_DISPLAYS, (int)i, (int)i == app->selected_display, l1, l2);
    }
    show_ctl(app->hwnd_detail, NULL);
    show_ctl(app->hwnd_list1, NULL);
    lv_clear_all(app->hwnd_list1);
    lv_add_col(app->hwnd_list1, 0, wdi_ui_t(app, L"EDID 时序项", L"Timing"), 140);
    lv_add_col(app->hwnd_list1, 1, wdi_ui_t(app, L"总计 (Total)", L"Total"), 110);
    lv_add_col(app->hwnd_list1, 2, wdi_ui_t(app, L"有效显示 (Active)", L"Active"), 120);
    lv_add_col(app->hwnd_list1, 3, wdi_ui_t(app, L"前沿 (Front Porch)", L"Front Porch"), 130);
    lv_add_col(app->hwnd_list1, 4, wdi_ui_t(app, L"同步宽度 (Sync)", L"Sync Width"), 120);
    lv_add_col(app->hwnd_list1, 5, wdi_ui_t(app, L"极性 / 像素时钟", L"Polarity / PClk"), 160);

    if (app->snap.display_count == 0) {
        SetWindowTextW(app->hwnd_detail, wdi_ui_t(app, L"未扫描到已连接显示器。", L"No connected displays found."));
        return;
    }
    const WdiDisplayInfo *d = &app->snap.displays[app->selected_display];
    WdiStrBuf b; wdi_sb_init(&b);
    wdi_sb_appendf(&b, L"Monitor: %s   |   GPU: %s\r\n", d->monitor_name, d->gpu_name);
    wdi_sb_appendf(&b, L"Mode: %dx%d @ %d Hz (%d bpp)   |   Scale: %d%%   |   Primary: %s\r\n",
                   d->width_px, d->height_px, d->refresh_hz, d->bpp,
                   d->scale_pct > 0 ? d->scale_pct : -1, d->is_primary ? L"Yes" : L"No");
    wdi_sb_appendf(&b, L"EDID: Mfr=%s  Model=%s  Date=%s  Size=%s  Serial=%s\r\n",
                   d->edid_mfr[0] ? d->edid_mfr : L"-", d->edid_model[0] ? d->edid_model : L"-",
                   d->edid_date[0] ? d->edid_date : L"-", d->phys_size[0] ? d->phys_size : L"-",
                   d->edid_serial[0] ? d->edid_serial : L"-");
    SetWindowTextW(app->hwnd_detail, wdi_sb_cstr(&b));
    wdi_sb_free(&b);

    if (d->pixel_clock_khz > 0) {
        wchar_t t0[32], t1[32], t2[32], t3[32], t4[64];
        _snwprintf(t0, 32, L"%d", d->h_active + d->h_blank);
        _snwprintf(t1, 32, L"%d", d->h_active);
        _snwprintf(t2, 32, L"%d", d->h_fp);
        _snwprintf(t3, 32, L"%d", d->h_sync);
        _snwprintf(t4, 64, L"%s  (%.2f MHz)", d->polarity, d->pixel_clock_khz / 1000.0);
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
        lv_set_cell(app->hwnd_list1, r, 5, d->timing_summary);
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
    show_ctl(app->hwnd_search, app->search_text);
    show_ctl(app->hwnd_btn_clear, wdi_ui_t(app, L"清除", L"Clear"));
    show_ctl(app->hwnd_chk_opt1, wdi_ui_t(app, L"显示已禁用/断开/不存在端点", L"Show Disabled/Unplugged/NotPresent"));
    SendMessageW(app->hwnd_chk_opt1, BM_SETCHECK, app->audio_show_inactive ? BST_CHECKED : BST_UNCHECKED, 0);
    show_ctl(app->hwnd_list1, NULL);
    show_ctl(app->hwnd_detail, NULL);
    show_ctl(app->hwnd_btn_act[0], wdi_ui_t(app, L"复制名称", L"Copy Name"));
    show_ctl(app->hwnd_btn_act[1], wdi_ui_t(app, L"复制 ID", L"Copy ID"));

    const wchar_t *def_play = L"-", *def_rec = L"-";
    int hidden_cnt = 0;
    for (size_t i = 0; i < app->snap.audio_count; i++) {
        if (app->snap.audio[i].is_default_play) def_play = app->snap.audio[i].name;
        if (app->snap.audio[i].is_default_rec) def_rec = app->snap.audio[i].name;
        if (!wdi_wstreq_ci(app->snap.audio[i].state, L"Active")) hidden_cnt++;
    }
    add_card(app, PAGE_AUDIO, 0, 1, wdi_ui_t(app, L"默认播放设备", L"Default Playback"), def_play);
    add_card(app, PAGE_AUDIO, 1, 1, wdi_ui_t(app, L"默认录音设备", L"Default Recording"), def_rec);

    lv_clear_all(app->hwnd_list1);
    lv_add_col(app->hwnd_list1, 0, wdi_ui_t(app, L"方向", L"Direction"), 90);
    lv_add_col(app->hwnd_list1, 1, wdi_ui_t(app, L"设备名称", L"Device Name"), 280);
    lv_add_col(app->hwnd_list1, 2, wdi_ui_t(app, L"状态", L"State"), 85);
    lv_add_col(app->hwnd_list1, 3, wdi_ui_t(app, L"默认标识", L"Default"), 105);
    lv_add_col(app->hwnd_list1, 4, wdi_ui_t(app, L"格式 / 总线", L"Format / Bus"), 140);
    lv_add_col(app->hwnd_list1, 5, wdi_ui_t(app, L"驱动 / 来源", L"Source"), 200);

    int row = 0;
    for (int rank = 0; rank <= 7; rank++) {
        for (size_t i = 0; i < app->snap.audio_count; i++) {
            const WdiAudioItem *a = &app->snap.audio[i];
            if (audio_sort_rank(a) != rank) continue;
            if (!app->audio_show_inactive && !wdi_wstreq_ci(a->state, L"Active")) continue;
            if (app->search_text[0] && !wdi_wcontains_ci(a->name, app->search_text) && !wdi_wcontains_ci(a->endpoint_id, app->search_text)) continue;
            int r = lv_add_row(app->hwnd_list1, row++, -1, a->direction);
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
        ? L"Showing %d items (%d inactive hidden unless checked; all raw items retained in TXT report). Core Audio on Vista+ / winmm on XP."
        : L"当前显示 %d 项（另有 %d 个已禁用/断开/不存在端点默认折叠，勾选上方可展开；TXT 报告完整保留全部原始枚举）。Vista+ 使用 MMDeviceAPI，XP 自动回退 winmm.dll。",
        row, hidden_cnt);
    SetWindowTextW(app->hwnd_detail, note);
}

static void fill_network(WdiApp *app) {
    show_ctl(app->hwnd_chk_opt1, wdi_ui_t(app, L"显示虚拟 / 筛选器接口", L"Show virtual / filter interfaces"));
    SendMessageW(app->hwnd_chk_opt1, BM_SETCHECK, app->net_show_virtual ? BST_CHECKED : BST_UNCHECKED, 0);
    if (app->selected_adapter >= (int)app->snap.adapter_count) app->selected_adapter = 0;

    int cards_shown = 0;
    for (size_t i = 0; i < app->snap.adapter_count && cards_shown < 8; i++) {
        const WdiNetAdapter *na = &app->snap.adapters[i];
        if (!app->net_show_virtual && na->is_virtual_or_filter) continue;
        wchar_t l1[128], l2[128];
        _snwprintf(l1, 128, L"● %s (%s)", na->name, na->status);
        _snwprintf(l2, 128, L"%s", na->ipv4[0] ? na->ipv4 : na->type_name);
        add_card(app, PAGE_NETWORK, (int)i, (int)i == app->selected_adapter, l1, l2);
        cards_shown++;
    }

    show_ctl(app->hwnd_detail, NULL);
    show_ctl(app->hwnd_list1, NULL);
    if (app->snap.adapter_count > 0) {
        const WdiNetAdapter *na = &app->snap.adapters[app->selected_adapter];
        WdiStrBuf b; wdi_sb_init(&b);
        wdi_sb_appendf(&b, L"%s  (%s)\r\nStatus=%s | Type=%s | MAC=%s | MTU=%lu | DHCP=%s | Speed=%I64u Mbps\r\n",
                       na->name, na->desc, na->status, na->type_name, na->mac[0] ? na->mac : L"-",
                       (unsigned long)na->mtu, na->dhcp_enabled == 1 ? L"Yes" : L"No",
                       na->speed_bps / 1000000ULL);
        wdi_sb_appendf(&b, L"IPv4: %s   |   IPv6: %s\r\nGateway: %s   |   DNS: %s\r\nProxy: %s (%s)   |   Firewall(D/P/Pub): %d/%d/%d   |   Hosts: %d",
                       na->ipv4[0] ? na->ipv4 : L"-", na->ipv6[0] ? na->ipv6 : L"-",
                       na->gateway[0] ? na->gateway : L"-", na->dns[0] ? na->dns : L"-",
                       app->snap.sys_proxy_enabled ? L"ON" : L"OFF", app->snap.sys_proxy_server,
                       app->snap.fw_domain, app->snap.fw_private, app->snap.fw_public, app->snap.hosts_entry_count);
        if (na->wlan_ssid[0]) {
            wdi_sb_appendf(&b, L"\r\nWLAN: SSID=%s  |  %s  |  Signal=%d%%  |  Rx/Tx=%d/%d Mbps",
                           na->wlan_ssid, na->wlan_phy, na->wlan_signal, na->wlan_rx_mbps, na->wlan_tx_mbps);
        }
        SetWindowTextW(app->hwnd_detail, wdi_sb_cstr(&b));
        wdi_sb_free(&b);
    } else {
        SetWindowTextW(app->hwnd_detail, wdi_ui_t(app, L"尚未扫描到网络适配器。", L"No network adapters scanned yet."));
    }

    lv_clear_all(app->hwnd_list1);
    lv_add_col(app->hwnd_list1, 0, wdi_ui_t(app, L"协议", L"Proto"), 60);
    lv_add_col(app->hwnd_list1, 1, wdi_ui_t(app, L"本地地址:端口", L"Local Endpoint"), 165);
    lv_add_col(app->hwnd_list1, 2, wdi_ui_t(app, L"远程地址:端口", L"Remote Endpoint"), 165);
    lv_add_col(app->hwnd_list1, 3, wdi_ui_t(app, L"状态", L"State"), 110);
    lv_add_col(app->hwnd_list1, 4, L"PID", 65);
    lv_add_col(app->hwnd_list1, 5, wdi_ui_t(app, L"进程名", L"Process"), 140);
    lv_add_col(app->hwnd_list1, 6, wdi_ui_t(app, L"进程路径", L"Process Path"), 240);

    for (size_t i = 0; i < app->snap.conn_count; i++) {
        const WdiNetConn *c = &app->snap.conns[i];
        wchar_t pb[24]; _snwprintf(pb, 24, L"%lu", (unsigned long)c->pid);
        int r = lv_add_row(app->hwnd_list1, (int)i, -1, c->proto);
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
    show_ctl(app->hwnd_btn_act[1], wdi_ui_t(app, L"生成脱敏分享副本", L"Export Shareable"));
    show_ctl(app->hwnd_btn_act[2], wdi_ui_t(app, L"导入/读取报告 (.txt)", L"Import Report (.txt)"));
    show_ctl(app->hwnd_btn_act[3], wdi_ui_t(app, L"打开报告目录", L"Open Folder"));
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
            L"尚未加载报告内容 — 请执行扫描，或点击「导入/读取报告 (.txt)」加载本机或他人分享的报告。",
            L"No report loaded yet — run a scan or click Import Report (.txt)."));
    }
}

static void fill_history(WdiApp *app) {
    show_ctl(app->hwnd_search, app->search_text);
    show_ctl(app->hwnd_btn_clear, wdi_ui_t(app, L"清除", L"Clear"));
    show_ctl(app->hwnd_btn_act[0], wdi_ui_t(app, L"刷新历史", L"Refresh"));
    show_ctl(app->hwnd_btn_act[1], wdi_ui_t(app, L"打开 TXT", L"Open TXT"));
    show_ctl(app->hwnd_btn_act[2], wdi_ui_t(app, L"软件内查看", L"View In App"));
    show_ctl(app->hwnd_btn_act[3], wdi_ui_t(app, L"对比两份报告", L"Compare (Diff)"));
    show_ctl(app->hwnd_btn_act[4], wdi_ui_t(app, L"删除记录", L"Delete"));
    show_ctl(app->hwnd_list1, NULL);

    lv_clear_all(app->hwnd_list1);
    lv_add_col(app->hwnd_list1, 0, wdi_ui_t(app, L"文件名", L"File Name"), 340);
    lv_add_col(app->hwnd_list1, 1, wdi_ui_t(app, L"模式", L"Mode"), 95);
    lv_add_col(app->hwnd_list1, 2, wdi_ui_t(app, L"大小", L"Size"), 95);
    lv_add_col(app->hwnd_list1, 3, wdi_ui_t(app, L"修改时间", L"Modified"), 155);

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

    show_ctl(app->hwnd_set_uicombo, NULL);
    show_ctl(app->hwnd_set_repcombo, NULL);
    show_ctl(app->hwnd_set_autoelev, wdi_ui_t(app, L"启动时自动请求管理员权限 (Vista+ UAC)", L"Request Admin (UAC) on startup (Vista+)"));
    const wchar_t *rlbls_zh[7] = {
        L"脱敏计算机名", L"脱敏本地路径 / 用户名", L"脱敏硬件序列号",
        L"脱敏 MAC 地址", L"脱敏 IPv4 地址", L"脱敏 PnP 唯一实例后缀",
        L"自动脱敏 IPv6 地址（已锁定关闭：遵循 TASK-0003-AUDIT-R7 门禁）"
    };
    const wchar_t *rlbls_en[7] = {
        L"Redact Hostname", L"Redact Local Paths / Username", L"Redact Hardware Serial Numbers",
        L"Redact MAC Addresses", L"Redact IPv4 Addresses", L"Redact PnP Unique Suffixes",
        L"Auto-Redact IPv6 (Locked OFF per TASK-0003-AUDIT-R7)"
    };
    for (int i = 0; i < 7; i++) show_ctl(app->hwnd_set_red[i], app->settings.ui_lang_en ? rlbls_en[i] : rlbls_zh[i]);
    show_ctl(app->hwnd_set_btn_unred, wdi_ui_t(app, L"一键开启全量无脱敏（Agent 完整诊断模式）", L"One-Click Unredacted Mode (Full AI Diag)"));
    show_ctl(app->hwnd_set_btn_restred, wdi_ui_t(app, L"恢复默认隐私脱敏", L"Restore Default Redaction"));
    show_ctl(app->hwnd_set_edit_root, app->settings.portable_root);
    show_ctl(app->hwnd_set_btn_browse, wdi_ui_t(app, L"更改目录...", L"Browse..."));
    show_ctl(app->hwnd_set_btn_reset, wdi_ui_t(app, L"恢复默认", L"Reset"));
    show_ctl(app->hwnd_set_btn_save, wdi_ui_t(app, L"保存便携设置", L"Save Settings"));
    show_ctl(app->hwnd_set_btn_elev, wdi_ui_t(app, L"以管理员身份重启 (UAC)", L"Restart as Admin (UAC)"));

    wchar_t rep_p[MAX_PATH], ini_p[MAX_PATH];
    _snwprintf(rep_p, MAX_PATH, L"%s: %s\\Reports", wdi_ui_t(app, L"报告目录", L"Reports"), app->settings.portable_root);
    _snwprintf(ini_p, MAX_PATH, L"%s: %s\\wdi_legacy_settings.ini", wdi_ui_t(app, L"配置文件", L"Config"), app->settings.portable_root);
    show_ctl(app->hwnd_set_lbl_rep, rep_p);
    show_ctl(app->hwnd_set_lbl_ini, ini_p);
}

void wdi_pages_show_current(WdiApp *app) {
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
}

void wdi_pages_layout_current(WdiApp *app, int rx, int ry, int rw, int rh) {
    int hdr_h = 30;
    int x = rx + 6, y = ry + hdr_h + 6, w = rw - 12, h = rh - hdr_h - 12;
    if (w < 100) w = 100;
    if (h < 80) h = 80;

    switch (app->current_page) {
        case PAGE_OVERVIEW:
            MoveWindow(app->hwnd_list1, x, y, w, h, TRUE);
            break;
        case PAGE_RUNTIMES:
            MoveWindow(app->hwnd_search, x, y, w > 360 ? 320 : w - 80, 24, TRUE);
            MoveWindow(app->hwnd_btn_clear, x + (w > 360 ? 326 : w - 74), y, 68, 24, TRUE);
            MoveWindow(app->hwnd_list1, x, y + 30, w, h - 30, TRUE);
            break;
        case PAGE_DIAGNOSTICS: {
            int cw = w / 3;
            for (int i = 0; i < WDI_CHAPTER_COUNT; i++) {
                int col = i % 3, row = i / 3;
                MoveWindow(app->hwnd_ch_chk[i], x + col * cw, y + row * 22, cw - 6, 20, TRUE);
            }
            int by = y + 5 * 22 + 6;
            MoveWindow(app->hwnd_btn_act[0], x, by, 76, 24, TRUE);
            MoveWindow(app->hwnd_btn_act[1], x + 82, by, 76, 24, TRUE);
            MoveWindow(app->hwnd_btn_act[2], x + 164, by, 150, 24, TRUE);
            int ly = by + 32, lh = (h - (ly - y) - 10) * 65 / 100;
            MoveWindow(app->hwnd_list1, x, ly, w, lh, TRUE);
            MoveWindow(app->hwnd_detail, x, ly + lh + 6, w, h - (ly - y) - lh - 6, TRUE);
            break;
        }
        case PAGE_EVENTS:
        case PAGE_HEALTH:
        case PAGE_DEVICES: {
            MoveWindow(app->hwnd_search, x, y, w > 360 ? 320 : w - 80, 24, TRUE);
            MoveWindow(app->hwnd_btn_clear, x + (w > 360 ? 326 : w - 74), y, 68, 24, TRUE);
            int ly = y + 30, lh = (h - 30) * 70 / 100;
            MoveWindow(app->hwnd_list1, x, ly, w, lh, TRUE);
            MoveWindow(app->hwnd_detail, x, ly + lh + 6, w, h - 30 - lh - 6, TRUE);
            break;
        }
        case PAGE_MEMORY: {
            int cx = x, cy = y, cw = 210, ch = 50;
            for (int i = 0; i < app->card_count; i++) {
                if (cx + cw > x + w && cx > x) { cx = x; cy += ch + 6; }
                MoveWindow(app->cards[i].hwnd, cx, cy, cw, ch, TRUE);
                cx += cw + 6;
            }
            int dy = app->card_count > 0 ? cy + ch + 10 : y;
            MoveWindow(app->hwnd_detail, x, dy, w, h - (dy - y), TRUE);
            break;
        }
        case PAGE_STORAGE:
        case PAGE_DISPLAYS: {
            int right_btn = (app->current_page == PAGE_STORAGE) ? 160 : 0;
            if (right_btn) MoveWindow(app->hwnd_btn_act[0], x + w - 154, ry + 3, 148, 24, TRUE);
            int cx = x, cy = y, cw = 210, ch = 50;
            for (int i = 0; i < app->card_count; i++) {
                if (cx + cw > x + w && cx > x) { cx = x; cy += ch + 6; }
                MoveWindow(app->cards[i].hwnd, cx, cy, cw, ch, TRUE);
                cx += cw + 6;
            }
            int dy = app->card_count > 0 ? cy + ch + 8 : y;
            int dh = (app->current_page == PAGE_STORAGE) ? 106 : 76;
            MoveWindow(app->hwnd_detail, x, dy, w, dh, TRUE);
            MoveWindow(app->hwnd_list1, x, dy + dh + 6, w, h - (dy - y) - dh - 6, TRUE);
            break;
        }
        case PAGE_AUDIO: {
            MoveWindow(app->hwnd_search, x, y, 200, 24, TRUE);
            MoveWindow(app->hwnd_btn_clear, x + 206, y, 56, 24, TRUE);
            MoveWindow(app->hwnd_btn_act[0], x + 268, y, 78, 24, TRUE);
            MoveWindow(app->hwnd_btn_act[1], x + 352, y, 68, 24, TRUE);
            MoveWindow(app->hwnd_chk_opt1, x + 428, y + 1, w - 432 > 140 ? w - 432 : 140, 22, TRUE);
            int cy = y + 32, cw = (w - 8) / 2;
            for (int i = 0; i < app->card_count && i < 2; i++)
                MoveWindow(app->cards[i].hwnd, x + i * (cw + 8), cy, cw, 50, TRUE);
            int ly = cy + 58, lh = h - (ly - y) - 44;
            MoveWindow(app->hwnd_list1, x, ly, w, lh, TRUE);
            MoveWindow(app->hwnd_detail, x, ly + lh + 6, w, 38, TRUE);
            break;
        }
        case PAGE_NETWORK: {
            MoveWindow(app->hwnd_chk_opt1, x, y, 260, 22, TRUE);
            int cx = x, cy = y + 26, cw = 185, ch = 46;
            for (int i = 0; i < app->card_count; i++) {
                if (cx + cw > x + w && cx > x) { cx = x; cy += ch + 6; }
                MoveWindow(app->cards[i].hwnd, cx, cy, cw, ch, TRUE);
                cx += cw + 6;
            }
            int dy = app->card_count > 0 ? cy + ch + 8 : y + 28;
            MoveWindow(app->hwnd_detail, x, dy, w, 82, TRUE);
            MoveWindow(app->hwnd_list1, x, dy + 88, w, h - (dy - y) - 88, TRUE);
            break;
        }
        case PAGE_REPORTS:
            MoveWindow(app->hwnd_btn_act[0], x, y, 120, 26, TRUE);
            MoveWindow(app->hwnd_btn_act[1], x + 128, y, 145, 26, TRUE);
            MoveWindow(app->hwnd_btn_act[2], x + 281, y, 165, 26, TRUE);
            MoveWindow(app->hwnd_btn_act[3], x + 454, y, 110, 26, TRUE);
            MoveWindow(app->hwnd_detail, x, y + 34, w, h - 34, TRUE);
            break;
        case PAGE_HISTORY:
            MoveWindow(app->hwnd_search, x, y, 240, 24, TRUE);
            MoveWindow(app->hwnd_btn_clear, x + 246, y, 60, 24, TRUE);
            MoveWindow(app->hwnd_btn_act[0], x + 314, y, 80, 24, TRUE);
            MoveWindow(app->hwnd_btn_act[1], x + 400, y, 80, 24, TRUE);
            MoveWindow(app->hwnd_btn_act[2], x + 486, y, 90, 24, TRUE);
            MoveWindow(app->hwnd_btn_act[3], x + 582, y, 108, 24, TRUE);
            MoveWindow(app->hwnd_btn_act[4], x + 696, y, 80, 24, TRUE);
            MoveWindow(app->hwnd_list1, x, y + 32, w, h - 32, TRUE);
            break;
        case PAGE_SETTINGS: {
            int sy = y + 26;
            MoveWindow(app->hwnd_set_uicombo, x + 10, sy, 160, 120, TRUE);
            MoveWindow(app->hwnd_set_repcombo, x + 190, sy, 190, 120, TRUE);
            sy += 34;
            MoveWindow(app->hwnd_set_autoelev, x + 10, sy, w - 20, 22, TRUE);
            sy += 30;
            for (int i = 0; i < 7; i++) {
                MoveWindow(app->hwnd_set_red[i], x + 10, sy, w - 20, 22, TRUE);
                sy += 24;
            }
            sy += 8;
            MoveWindow(app->hwnd_set_btn_unred, x + 10, sy, 290, 26, TRUE);
            MoveWindow(app->hwnd_set_btn_restred, x + 310, sy, 180, 26, TRUE);
            sy += 38;
            MoveWindow(app->hwnd_set_edit_root, x + 10, sy, w - 210, 24, TRUE);
            MoveWindow(app->hwnd_set_btn_browse, x + w - 192, sy, 88, 24, TRUE);
            MoveWindow(app->hwnd_set_btn_reset, x + w - 98, sy, 86, 24, TRUE);
            sy += 32;
            MoveWindow(app->hwnd_set_lbl_rep, x + 10, sy, w - 20, 20, TRUE);
            sy += 22;
            MoveWindow(app->hwnd_set_lbl_ini, x + 10, sy, w - 20, 20, TRUE);
            sy += 32;
            MoveWindow(app->hwnd_set_btn_save, x + 10, sy, 140, 28, TRUE);
            MoveWindow(app->hwnd_set_btn_elev, x + 162, sy, 200, 28, TRUE);
            break;
        }
    }
}

void wdi_pages_draw_card(WdiApp *app, const DRAWITEMSTRUCT *dis) {
    int slot = (int)dis->CtlID - IDC_CARD_BASE;
    if (slot < 0 || slot >= app->card_count) return;
    const WdiCardItem *c = &app->cards[slot];
    HDC hdc = dis->hDC;
    RECT rc = dis->rcItem;
    HBRUSH bg = CreateSolidBrush(c->is_selected ? RGB(0xCC, 0xE8, 0xFF) : RGB(0xF7, 0xF7, 0xF7));
    FillRect(hdc, &rc, bg);
    DeleteObject(bg);
    HPEN pen = CreatePen(PS_SOLID, 1, c->is_selected ? RGB(0x00, 0x78, 0xD7) : RGB(0xC8, 0xC8, 0xC8));
    HPEN oldp = (HPEN)SelectObject(hdc, pen);
    HBRUSH oldb = (HBRUSH)SelectObject(hdc, GetStockObject(NULL_BRUSH));
    Rectangle(hdc, rc.left, rc.top, rc.right, rc.bottom);
    SelectObject(hdc, oldb); SelectObject(hdc, oldp);
    DeleteObject(pen);

    SetBkMode(hdc, TRANSPARENT);
    SetTextColor(hdc, RGB(0x11, 0x11, 0x11));
    HFONT oldf = (HFONT)SelectObject(hdc, app->font_bold);
    RECT r1 = { rc.left + 8, rc.top + 6, rc.right - 8, rc.top + 25 };
    DrawTextW(hdc, c->line1, -1, &r1, DT_LEFT | DT_SINGLELINE | DT_END_ELLIPSIS | DT_VCENTER);
    SelectObject(hdc, app->font_small);
    SetTextColor(hdc, RGB(0x4A, 0x4A, 0x4A));
    RECT r2 = { rc.left + 8, rc.top + 25, rc.right - 8, rc.bottom - 5 };
    DrawTextW(hdc, c->line2, -1, &r2, DT_LEFT | DT_SINGLELINE | DT_END_ELLIPSIS | DT_VCENTER);
    SelectObject(hdc, oldf);
}

void wdi_pages_paint_header(WdiApp *app, HDC hdc, RECT rc_right) {
    RECT hdr = { rc_right.left + 1, rc_right.top + 1, rc_right.right - 1, rc_right.top + 30 };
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
    DrawIconEx(hdc, hdr.left + 8, hdr.top + 6, app->icons.h16[ICO_MAP[app->current_page]], 16, 16, 0, NULL, DI_NORMAL);
    SetBkMode(hdc, TRANSPARENT);
    SetTextColor(hdc, RGB(0x11, 0x11, 0x11));
    HFONT oldf = (HFONT)SelectObject(hdc, app->font_bold);
    RECT tr = { hdr.left + 30, hdr.top, hdr.right - 170, hdr.bottom };
    DrawTextW(hdc, app->settings.ui_lang_en ? TITLES_EN[app->current_page] : TITLES_ZH[app->current_page],
              -1, &tr, DT_LEFT | DT_VCENTER | DT_SINGLELINE);
    if (app->current_page == PAGE_SETTINGS) {
        SetTextColor(hdc, RGB(0x00, 0x5A, 0x9E));
        RECT l1 = { rc_right.left + 16, rc_right.top + 36, rc_right.right - 16, rc_right.top + 54 };
        DrawTextW(hdc, app->settings.ui_lang_en ? L"Language & Report Options (saved to wdi_legacy_settings.ini)" : L"界面与报告语言设置（保存至便携配置文件 wdi_legacy_settings.ini）",
                  -1, &l1, DT_LEFT | DT_SINGLELINE | DT_VCENTER);
    }
    SelectObject(hdc, oldf);
}

void wdi_pages_on_command(WdiApp *app, WORD id, WORD code, HWND ctrl) {
    (void)ctrl;
    if (id >= IDC_CARD_BASE && id < IDC_CARD_BASE + app->card_count) {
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
    if (id == IDC_BTN_CLEAR_SEARCH) {
        app->search_text[0] = L'\0';
        SetWindowTextW(app->hwnd_search, L"");
        wdi_pages_show_current(app);
        wdi_ui_layout(app);
        return;
    }
    if (id == IDC_CHK_OPTION1 && app->current_page == PAGE_NETWORK) {
        app->net_show_virtual = (SendMessageW(app->hwnd_chk_opt1, BM_GETCHECK, 0, 0) == BST_CHECKED);
        wdi_ui_switch_page(app, PAGE_NETWORK);
        return;
    }
    if (id == IDC_CHK_OPTION1 && app->current_page == PAGE_AUDIO) {
        app->audio_show_inactive = (SendMessageW(app->hwnd_chk_opt1, BM_GETCHECK, 0, 0) == BST_CHECKED);
        wdi_ui_switch_page(app, PAGE_AUDIO);
        return;
    }
    if (app->current_page == PAGE_STORAGE && id == IDC_BTN_ACTION1) {
        app->smart_hex_mode = !app->smart_hex_mode;
        wdi_ui_switch_page(app, PAGE_STORAGE);
        return;
    }
    if (app->current_page == PAGE_DIAGNOSTICS) {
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
    if (app->current_page == PAGE_AUDIO) {
        int sel = ListView_GetNextItem(app->hwnd_list1, -1, LVNI_SELECTED);
        if (sel >= 0) {
            wchar_t buf[256];
            if (id == IDC_BTN_ACTION1) { lv_get_cell(app->hwnd_list1, sel, 1, buf, 256); wdi_ui_copy_clipboard(app->hwnd_main, buf); }
            else if (id == IDC_BTN_ACTION2) { lv_get_cell(app->hwnd_list1, sel, 5, buf, 256); wdi_ui_copy_clipboard(app->hwnd_main, buf); }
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
        } else if (id == IDC_BTN_ACTION3) wdi_dlg_import_report(app);
        else if (id == IDC_BTN_ACTION4) {
            wchar_t rd[MAX_PATH]; _snwprintf(rd, MAX_PATH, L"%s\\Reports", app->settings.portable_root);
            CreateDirectoryW(rd, NULL);
            ShellExecuteW(app->hwnd_main, L"open", rd, NULL, NULL, SW_SHOW);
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
                wchar_t *txt = NULL; size_t len = 0; DWORD e = 0;
                HANDLE h = INVALID_HANDLE_VALUE; wchar_t err[256] = L"";
                if (wdi_safe_open_read_file_in_root(app->settings.portable_root, full, &h, err, 256)) {
                    CloseHandle(h);
                    if (wdi_read_text_file_auto(full, &txt, &len, &e) && txt) {
                        if (app->snap.imported_text) free(app->snap.imported_text);
                        app->snap.imported_text = txt; app->snap.is_imported_report = 1;
                        wdi_wcopy(app->snap.last_report_path, MAX_PATH, full);
                        app->has_snap = 1;
                        wdi_ui_update_badge(app);
                        wdi_ui_switch_page(app, PAGE_REPORTS);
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
            wdi_settings_save(&app->settings);
            wdi_ui_rebuild_menu(app);
            wdi_ui_rebuild_tree(app);
            wdi_ui_update_toolbar_texts(app);
            wdi_ui_switch_page(app, PAGE_SETTINGS);
            wdi_ui_set_status(app, wdi_ui_t(app, L"便携设置已保存", L"Portable settings saved"), 0);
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
        SetWindowTextW(app->hwnd_detail, buf);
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
        SetWindowTextW(app->hwnd_detail, buf);
    }
}

void wdi_pages_on_list_dblclick(WdiApp *app, HWND hwnd_list, int row) {
    if (hwnd_list != app->hwnd_list1 || row < 0) return;
    if (app->current_page == PAGE_OVERVIEW) {
        static const int ROW_PAGES[] = { PAGE_OVERVIEW, PAGE_OVERVIEW, PAGE_OVERVIEW, PAGE_MEMORY, PAGE_OVERVIEW, PAGE_STORAGE, PAGE_DISPLAYS, PAGE_NETWORK, PAGE_SETTINGS, PAGE_RUNTIMES, PAGE_EVENTS };
        if (row < 11 && ROW_PAGES[row] != PAGE_OVERVIEW) wdi_ui_switch_page(app, ROW_PAGES[row]);
        return;
    }
    if (app->current_page == PAGE_EVENTS || app->current_page == PAGE_HEALTH || app->current_page == PAGE_DEVICES) {
        wchar_t txt[1500];
        GetWindowTextW(app->hwnd_detail, txt, 1500);
        wdi_dlg_text_viewer(app, wdi_ui_t(app, L"完整详情", L"Full Details"), txt);
    }
}
