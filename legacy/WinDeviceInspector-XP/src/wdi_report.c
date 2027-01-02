#include "wdi_report.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <wchar.h>
#include <wctype.h>

static const wchar_t *pick(int lang, const wchar_t *zh, const wchar_t *en) {
    return (lang == 1) ? en : zh;
}

static const wchar_t *val_or_na(int lang, const wchar_t *v) {
    if (v && v[0]) return v;
    return (lang == 1) ? L"[NotAvailable]" : L"[\x672A\x83B7\x53D6\x5230]";
}

static void append_padded_display(WdiStrBuf *out, const wchar_t *s, int target_cols) {
    int col = 0;
    if (s) {
        for (const wchar_t *p = s; *p; p++) {
            wdi_sb_append_char(out, *p);
            col += (*p > 0x7F) ? 2 : 1;
        }
    }
    while (col < target_cols) { wdi_sb_append_char(out, L' '); col++; }
}

void wdi_generate_txt_report(const WdiSnapshot *s, int lang, WdiStrBuf *out) {
    wdi_sb_clear(out);
    int is_en = (lang == 1);
    wdi_sb_append(out, L"[RAW UNREDACTED REPORT | \x539F\x59CB\x672A\x8131\x654F\x62A5\x544A] Contains real hostname, paths, serials, and network addresses. Do not share directly.\r\n");
    wdi_sb_append(out, L"================================================================================\r\n");
    wdi_sb_appendf(out, L"WinDevice-Inspector Legacy | %s\r\n",
                   pick(lang, L"Windows \x8BBE\x5907\x8BCA\x65AD\x4E0E\x62A5\x544A\x5BFC\x51FA (XP SP3 - Win11)",
                        L"Windows Device Diagnostic Report (XP SP3 - Win11 Native Win32)"));
    wdi_sb_append(out, L"FormatVersion: WDI-TXT-15CH-v2 | Edition: Native-Win32-i686 | Encoding: UTF-8 BOM | LineEnding: CRLF\r\n");
    wdi_sb_appendf(out, L"ScanId: %s\r\n", s->scan_id[0] ? s->scan_id : L"-");
    wdi_sb_appendf(out, L"ScanMode: %s\r\n", s->mode_name);
    wdi_sb_appendf(out, L"SoftwareVersion: %s (Win32 XP/Win7/Win10/Win11)\r\n", WDI_LEGACY_VERSION);
    wdi_sb_appendf(out, L"Computer Name: %s\r\n", val_or_na(lang, s->basic.computer_name));
    wdi_sb_appendf(out, L"Started (Local): %s | Ended: %s | DurationMs: %lu ms\r\n",
                   s->started_local, s->ended_local, (unsigned long)s->total_duration_ms);
    wdi_sb_appendf(out, L"Privilege: %s\r\n", s->is_elevated ? L"Administrator" : L"StandardUser");
    wchar_t long_root[MAX_PATH];
    DWORD lrn = GetLongPathNameW(s->portable_root, long_root, MAX_PATH);
    if (lrn == 0 || lrn >= MAX_PATH) wdi_wcopy(long_root, MAX_PATH, s->portable_root);
    wdi_sb_appendf(out, L"PortableRoot: %s\r\n", long_root);
    wdi_sb_append(out, L"================================================================================\r\n\r\n");

    wdi_sb_appendf(out, L"[TOC] %s\r\n", pick(lang, L"\x56FA\x5B9A 15 \x7AE0\x76EE\x5F55\x7D22\x5F15", L"Fixed 15-Chapter Index"));
    for (int i = 0; i < WDI_CHAPTER_COUNT; i++) {
        wdi_sb_appendf(out, L"  [%02d] ", s->modules[i].chapter);
        append_padded_display(out, is_en ? s->modules[i].name_en : s->modules[i].name_zh, 26);
        wdi_sb_append(out, L" | Status=");
        append_padded_display(out, wdi_status_name(s->modules[i].status, is_en), is_en ? 16 : 8);
        wdi_sb_appendf(out, L" | Duration=%lums\r\n", (unsigned long)s->modules[i].duration_ms);
    }
    wdi_sb_append_crlf(out);

    /* [01] Computer Overview */
    wdi_sb_appendf(out, L"[01] %s\r\n--------------------------------------------------------------------------------\r\n",
                   pick(lang, s->modules[0].name_zh, s->modules[0].name_en));
    wdi_sb_appendf(out, L"  OS: %s | DisplayVer=%s | Build=%lu.%lu | Arch=%s | SP=%s\r\n",
                   val_or_na(lang, s->basic.os_product),
                   val_or_na(lang, s->basic.os_display_ver),
                   (unsigned long)s->basic.os_build, (unsigned long)s->basic.os_ubr,
                   val_or_na(lang, s->basic.os_arch),
                   s->basic.os_csd[0] ? s->basic.os_csd : (s->basic.os_major >= 10 ? L"\x2014" : val_or_na(lang, s->basic.os_csd)));
    wdi_sb_appendf(out, L"  InstallDate: %s | LastBoot: %s | Uptime: %s\r\n",
                   val_or_na(lang, s->basic.os_install_date),
                   val_or_na(lang, s->basic.boot_time_text),
                   val_or_na(lang, s->basic.uptime_text));
    wdi_sb_appendf(out, L"  TimeZone: %s | Locale: %s\r\n\r\n",
                   val_or_na(lang, s->basic.timezone_name),
                   val_or_na(lang, s->basic.locale_name));

    /* [02] CPU */
    wdi_sb_appendf(out, L"[02] %s\r\n--------------------------------------------------------------------------------\r\n",
                   pick(lang, s->modules[1].name_zh, s->modules[1].name_en));
    wdi_sb_appendf(out, L"  CPU: %s | Vendor=%s | LogicalProcessors=%lu | ~MHz=%lu\r\n",
                   val_or_na(lang, s->basic.cpu_name),
                   val_or_na(lang, s->basic.cpu_vendor),
                   (unsigned long)s->basic.cpu_logical_cores,
                   (unsigned long)s->basic.cpu_mhz);
    wdi_sb_appendf(out, L"  Identifier: %s\r\n\r\n", val_or_na(lang, s->basic.cpu_identifier));

    /* [03] GPU */
    wdi_sb_appendf(out, L"[03] %s\r\n--------------------------------------------------------------------------------\r\n",
                   pick(lang, s->modules[2].name_zh, s->modules[2].name_en));
    for (size_t i = 0; i < s->gpu_count; i++) {
        const WdiGpuInfo *g = &s->gpus[i];
        wchar_t vb[48] = L"";
        if (g->vram_bytes > 0) wdi_fmt_bytes(g->vram_bytes, vb, 48);
        wdi_sb_appendf(out, L"  [GPU-%02u] %s | Vendor=%s | Virtual=%s | Problem=%lu\r\n",
                       (unsigned)(i + 1), val_or_na(lang, g->name), val_or_na(lang, g->vendor),
                       g->is_virtual ? L"Yes" : L"No", (unsigned long)g->problem_code);
        wdi_sb_appendf(out, L"      VRAM=%s | PCIe=%s | Driver=%s (%s) INF=%s\r\n",
                       vb[0] ? vb : L"N/A",
                       g->pcie_link[0] ? g->pcie_link : L"N/A",
                       val_or_na(lang, g->driver_ver),
                       val_or_na(lang, g->driver_date),
                       val_or_na(lang, g->inf_name));
        wdi_sb_appendf(out, L"      PnP=%s\r\n", val_or_na(lang, g->pnp_id));
    }
    wdi_sb_append_crlf(out);

    /* [04] Motherboard & BIOS */
    wdi_sb_appendf(out, L"[04] %s\r\n--------------------------------------------------------------------------------\r\n",
                   pick(lang, s->modules[3].name_zh, s->modules[3].name_en));
    wdi_sb_appendf(out, L"  Baseboard: %s | %s | Ver=%s | Serial=%s\r\n",
                   val_or_na(lang, s->basic.mobo_vendor),
                   val_or_na(lang, s->basic.mobo_product),
                   val_or_na(lang, s->basic.mobo_version),
                   val_or_na(lang, s->basic.mobo_serial));
    wdi_sb_appendf(out, L"  BIOS: %s | Ver=%s | Date=%s | Firmware=%s\r\n\r\n",
                   val_or_na(lang, s->basic.bios_vendor),
                   val_or_na(lang, s->basic.bios_version),
                   val_or_na(lang, s->basic.bios_date),
                   val_or_na(lang, s->basic.firmware_mode));

    /* [05] Memory */
    wdi_sb_appendf(out, L"[05] %s\r\n--------------------------------------------------------------------------------\r\n",
                   pick(lang, s->modules[4].name_zh, s->modules[4].name_en));
    wchar_t rt[48], ra[48];
    wdi_fmt_bytes(s->basic.ram_total_bytes, rt, 48);
    wdi_fmt_bytes(s->basic.ram_avail_bytes, ra, 48);
    wdi_sb_appendf(out, L"  TotalRAM=%s | Available=%s | Load=%lu%% | DIMMCount=%u\r\n",
                   rt, ra, (unsigned long)s->basic.mem_load_percent, (unsigned)s->dimm_count);
    for (size_t i = 0; i < s->dimm_count; i++) {
        const WdiDimmInfo *d = &s->dimms[i];
        wchar_t db[48], volt[32] = L""; wdi_fmt_bytes(d->capacity_bytes, db, 48);
        if (d->voltage_mv > 0) _snwprintf(volt, 32, L" | %lu mV", (unsigned long)d->voltage_mv);
        wdi_sb_appendf(out, L"  [DIMM-%02u] Slot=%s | Bank=%s | %s %s @ %lu MHz%s | Mfr=%s | Part=%s | Serial=%s\r\n",
                       (unsigned)(i + 1), d->slot, d->bank, db, d->type_name,
                       (unsigned long)d->speed_mhz, volt,
                       val_or_na(lang, d->manufacturer),
                       val_or_na(lang, d->part_number),
                       val_or_na(lang, d->serial));
    }
    wdi_sb_append_crlf(out);

    /* [06] PnP Devices */
    wdi_sb_appendf(out, L"[06] %s (Count=%u)\r\n--------------------------------------------------------------------------------\r\n",
                   pick(lang, s->modules[5].name_zh, s->modules[5].name_en), (unsigned)s->pnp_count);
    size_t pnp_lim = s->pnp_count > 2000 ? 2000 : s->pnp_count;
    for (size_t i = 0; i < pnp_lim; i++) {
        const WdiPnpDevice *d = &s->pnp[i];
        wdi_sb_appendf(out, L"  [DEV-%04u] [%s] %s | Mfr=%s | Prob=%lu | ID=%s\r\n",
                       (unsigned)(i + 1), d->class_name[0] ? d->class_name : L"-",
                       d->name, d->manufacturer[0] ? d->manufacturer : L"-",
                       (unsigned long)d->problem_code, d->instance_id);
    }
    if (s->pnp_count > pnp_lim)
        wdi_sb_appendf(out, L"  ... (%u more devices truncated in TXT summary)\r\n", (unsigned)(s->pnp_count - pnp_lim));
    wdi_sb_append_crlf(out);

    /* [07] Drivers */
    wdi_sb_appendf(out, L"[07] %s\r\n--------------------------------------------------------------------------------\r\n",
                   pick(lang, s->modules[6].name_zh, s->modules[6].name_en));
    size_t drv_out = 0;
    for (size_t i = 0; i < s->pnp_count && drv_out < 1000; i++) {
        const WdiPnpDevice *d = &s->pnp[i];
        if (!d->driver_ver[0] && !d->inf_name[0]) continue;
        wdi_sb_appendf(out, L"  [DRV-%04u] %s | Ver=%s | Date=%s | INF=%s\r\n",
                       (unsigned)(++drv_out), d->name,
                       val_or_na(lang, d->driver_ver), val_or_na(lang, d->driver_date),
                       val_or_na(lang, d->inf_name));
    }
    wdi_sb_append_crlf(out);

    /* [08] Storage & SMART */
    wdi_sb_appendf(out, L"[08] %s\r\n--------------------------------------------------------------------------------\r\n",
                   pick(lang, s->modules[7].name_zh, s->modules[7].name_en));
    for (size_t i = 0; i < s->disk_count; i++) {
        const WdiDiskInfo *dk = &s->disks[i];
        wchar_t sz[48]; wdi_fmt_bytes(dk->size_bytes, sz, 48);
        wdi_sb_appendf(out, L"  [DISK-%d] %s | Size=%s | Bus=%s | Media=%s | Part=%s | Letters=%s | FW=%s | Serial=%s\r\n",
                       dk->disk_number, dk->model, sz, dk->bus_type, dk->media_type, dk->partition_style,
                       dk->drive_letters[0] ? dk->drive_letters : L"-",
                       val_or_na(lang, dk->firmware), val_or_na(lang, dk->serial));
        wdi_sb_appendf(out, L"      SMART: Status=%s | Source=%s | Temp=%s | Health=%s | POH=%s | Cycles=%s\r\n",
                       wdi_status_name(dk->smart_status, is_en), dk->smart_source,
                       dk->has_temp ? L"OK" : L"N/A",
                       dk->has_health ? L"OK" : L"N/A",
                       dk->has_poh ? L"OK" : L"N/A",
                       dk->has_cycles ? L"OK" : L"N/A");
        if (dk->has_temp || dk->has_health || dk->has_poh || dk->has_cycles) {
            wchar_t tb[24], hb[24], pb[32], cb[32];
            if (dk->has_temp) _snwprintf(tb, 24, L"%dC", dk->temp_c); else wdi_wcopy(tb, 24, L"N/A");
            if (dk->has_health) _snwprintf(hb, 24, L"%d%%", dk->health_pct); else wdi_wcopy(hb, 24, L"N/A");
            if (dk->has_poh) _snwprintf(pb, 32, L"%I64u", dk->power_on_hours); else wdi_wcopy(pb, 32, L"N/A");
            if (dk->has_cycles) _snwprintf(cb, 32, L"%I64u", dk->power_cycles); else wdi_wcopy(cb, 32, L"N/A");
            wdi_sb_appendf(out, L"      Summary: Temp=%s Health=%s PowerOnHours=%s PowerCycles=%s\r\n",
                           tb, hb, pb, cb);
        }
        for (size_t j = 0; j < dk->attr_count; j++) {
            const WdiSmartAttr *a = &dk->attrs[j];
            wdi_sb_appendf(out, L"        [%02X] %s | Cur=%u Worst=%u | Raw=%s (0x%I64X) | %s\r\n",
                           a->id, a->name, a->cur, a->worst, a->raw_text, (unsigned long long)a->raw, a->status);
        }
    }
    for (size_t i = 0; i < s->vol_count; i++) {
        const WdiVolumeInfo *v = &s->volumes[i];
        wchar_t vt[48], vf[48]; wdi_fmt_bytes(v->total_bytes, vt, 48); wdi_fmt_bytes(v->free_bytes, vf, 48);
        wdi_sb_appendf(out, L"  [VOL] %s Label=%s FS=%s | Total=%s Free=%s | Dirty=%s\r\n",
                       v->drive_letter, val_or_na(lang, v->label), val_or_na(lang, v->fs_name), vt, vf,
                       v->is_dirty == 1 ? L"DIRTY" : (v->is_dirty == 0 ? L"Clean" : L"Unknown"));
    }
    wdi_sb_append_crlf(out);

    /* [09] Displays & Audio */
    wdi_sb_appendf(out, L"[09] %s\r\n--------------------------------------------------------------------------------\r\n",
                   pick(lang, s->modules[8].name_zh, s->modules[8].name_en));
    for (size_t i = 0; i < s->display_count; i++) {
        const WdiDisplayInfo *d = &s->displays[i];
        wdi_sb_appendf(out, L"  [DSP-%02u] %s | GPU=%s | %dx%d@%dHz %dbpp | Primary=%s | Scale=%s | EDID=%s/%s/%s\r\n",
                       (unsigned)(i + 1), d->monitor_name, d->gpu_name,
                       d->width_px, d->height_px, d->refresh_hz, d->bpp,
                       d->is_primary ? L"Yes" : L"No",
                       d->scale_pct > 0 ? L"OK" : L"N/A",
                       d->edid_mfr[0] ? d->edid_mfr : L"-",
                       d->edid_date[0] ? d->edid_date : L"-",
                       d->phys_size[0] ? d->phys_size : L"-");
        if (d->scale_pct > 0) wdi_sb_appendf(out, L"      ScalePercent=%d%%\r\n", d->scale_pct);
        if (d->timing_summary[0]) wdi_sb_appendf(out, L"      EDID Timing: %s | Polarity=%s\r\n", d->timing_summary, d->polarity);
    }
    for (size_t i = 0; i < s->audio_count; i++) {
        const WdiAudioItem *a = &s->audio[i];
        wdi_sb_appendf(out, L"  [AUD-%02u] [%s] %s | State=%s | DefPlay=%d DefRec=%d DefComm=%d | %s\r\n",
                       (unsigned)(i + 1), a->direction, a->name, a->state,
                       a->is_default_play, a->is_default_rec, a->is_default_comm,
                       a->format_text[0] ? a->format_text : a->bus);
    }
    wdi_sb_append_crlf(out);

    /* [10] Network */
    wdi_sb_appendf(out, L"[10] %s\r\n--------------------------------------------------------------------------------\r\n",
                   pick(lang, s->modules[9].name_zh, s->modules[9].name_en));
    for (size_t i = 0; i < s->adapter_count; i++) {
        const WdiNetAdapter *na = &s->adapters[i];
        wdi_sb_appendf(out, L"  [NET-%02u] %s (%s) | Type=%s Status=%s MAC=%s MTU=%lu DHCP=%s\r\n",
                       (unsigned)(i + 1), na->name, na->desc, na->type_name, na->status,
                       na->mac[0] ? na->mac : L"-", (unsigned long)na->mtu,
                       na->dhcp_enabled == 1 ? L"Yes" : (na->dhcp_enabled == 0 ? L"No" : L"Unknown"));
        wdi_sb_appendf(out, L"      IPv4=[%s] | IPv6=[%s] | GW=[%s] | DNS=[%s]\r\n",
                       na->ipv4, na->ipv6, na->gateway, na->dns);
        if (na->wlan_ssid[0]) {
            wdi_sb_appendf(out, L"      WLAN: SSID=%s BSSID=%s PHY=%s Signal=%d%% Rate(Rx/Tx)=%d/%d Mbps\r\n",
                           na->wlan_ssid, na->wlan_bssid, na->wlan_phy, na->wlan_signal,
                           na->wlan_rx_mbps, na->wlan_tx_mbps);
        }
    }
    wdi_sb_appendf(out, L"  [Proxy] Enabled=%s Server=%s | [Firewall] Domain=%d Private=%d Public=%d | [Hosts] Entries=%d\r\n",
                   s->sys_proxy_enabled ? L"Yes" : L"No", val_or_na(lang, s->sys_proxy_server),
                   s->fw_domain, s->fw_private, s->fw_public, s->hosts_entry_count);
    wdi_sb_appendf(out, L"  [Connections] Count=%u\r\n", (unsigned)s->conn_count);
    size_t clim = s->conn_count > 400 ? 400 : s->conn_count;
    for (size_t i = 0; i < clim; i++) {
        const WdiNetConn *c = &s->conns[i];
        wdi_sb_appendf(out, L"      %s %s -> %s | %s | PID=%lu %s\r\n",
                       c->proto, c->local_ep, c->remote_ep, c->state, (unsigned long)c->pid, c->proc_name);
    }
    if (s->conn_count > clim)
        wdi_sb_appendf(out, L"      ... (%u more connections truncated in TXT summary)\r\n", (unsigned)(s->conn_count - clim));
    wdi_sb_append_crlf(out);

    /* [11] Runtimes & Health */
    wdi_sb_appendf(out, L"[11] %s\r\n--------------------------------------------------------------------------------\r\n",
                   pick(lang, s->modules[10].name_zh, s->modules[10].name_en));
    wdi_sb_appendf(out, L"  [Runtimes] Count=%u\r\n", (unsigned)s->runtime_count);
    for (size_t i = 0; i < s->runtime_count; i++) {
        const WdiRuntimeItem *r = &s->runtimes[i];
        wdi_sb_appendf(out, L"      [%s] %s | Ver=%s | Arch=%s | Date=%s (%s)\r\n",
                       r->category, r->name, r->version, r->arch, r->date_text, r->date_source);
    }
    wdi_sb_appendf(out, L"  [Health/Startup] Count=%u | PendingReboot=%s\r\n",
                   (unsigned)s->health_count, s->pending_reboot == 1 ? L"Yes" : (s->pending_reboot == 0 ? L"No" : L"Unknown"));
    for (size_t i = 0; i < s->health_count; i++) {
        const WdiHealthItem *h = &s->health[i];
        wdi_sb_appendf(out, L"      [%s] %s (%s) | %s\r\n", h->category, h->name, h->status, h->summary);
    }
    wdi_sb_append_crlf(out);

    /* [12] Power */
    wdi_sb_appendf(out, L"[12] %s\r\n--------------------------------------------------------------------------------\r\n",
                   pick(lang, s->modules[11].name_zh, s->modules[11].name_en));
    wdi_sb_appendf(out, L"  AC/DC=%s | BatteryPresence=%s | Charge=%d%% | Plan=%s\r\n\r\n",
                   val_or_na(lang, s->power_ac_dc), val_or_na(lang, s->battery_presence),
                   s->battery_pct, val_or_na(lang, s->power_plan));

    /* [13] Security */
    wdi_sb_appendf(out, L"[13] %s\r\n--------------------------------------------------------------------------------\r\n",
                   pick(lang, s->modules[12].name_zh, s->modules[12].name_en));
    wdi_sb_appendf(out, L"  UAC=%d (ConsentPrompt=%lu) | HVCI=%d | DefenderRTP=%d | FW(D/P/Pub)=%d/%d/%d\r\n\r\n",
                   s->uac_enabled, (unsigned long)s->uac_consent_prompt, s->hvci_state, s->defender_rtp,
                   s->fw_domain, s->fw_private, s->fw_public);

    /* [14] Events & Dumps */
    wdi_sb_appendf(out, L"[14] %s\r\n--------------------------------------------------------------------------------\r\n",
                   pick(lang, s->modules[13].name_zh, s->modules[13].name_en));
    wdi_sb_appendf(out, L"  MinidumpStatus=%s Count=%d | WerStatus=%s Count=%d | TotalEvents=%u\r\n",
                   wdi_status_name(s->minidump_status, is_en), s->minidump_count,
                   wdi_status_name(s->wer_status, is_en), s->wer_count, (unsigned)s->event_count);
    for (size_t i = 0; i < s->event_count; i++) {
        const WdiEventItem *e = &s->events[i];
        wdi_sb_appendf(out, L"  [%s] %s | %s | %s EventID=%lu | %s\r\n",
                       e->topic, e->time_text, e->level, e->provider, (unsigned long)e->event_id, e->message);
    }
    wdi_sb_append_crlf(out);

    /* [15] Coverage & Sources */
    wdi_sb_appendf(out, L"[15] %s\r\n--------------------------------------------------------------------------------\r\n",
                   pick(lang, s->modules[14].name_zh, s->modules[14].name_en));
    for (int i = 0; i < WDI_CHAPTER_COUNT; i++) {
        wdi_sb_appendf(out, L"  [Ch%02d] %s | Status=%s | Source=%s | Duration=%lums\r\n",
                       s->modules[i].chapter, s->modules[i].id,
                       wdi_status_name(s->modules[i].status, is_en),
                       s->modules[i].source, (unsigned long)s->modules[i].duration_ms);
    }
    for (size_t i = 0; i < s->error_count; i++) {
        wdi_sb_appendf(out, L"  ERROR [%s] (%s): %s\r\n", s->errors[i].code, s->errors[i].source, s->errors[i].message);
    }
    /* Field-level completeness honesty summary */
    WdiStrBuf gaps; wdi_sb_init(&gaps);
    for (size_t i = 0; i < s->disk_count; i++) {
        if (!s->disks[i].has_health && !s->disks[i].has_poh) {
            wdi_sb_appendf(&gaps, L"%sCh08:SMART(Disk%d:%s)", gaps.len ? L"; " : L"", s->disks[i].disk_number, wdi_status_name(s->disks[i].smart_status, 1));
        }
    }
    for (size_t i = 0; i < s->vol_count; i++) {
        if (s->volumes[i].is_dirty < 0) {
            wdi_sb_appendf(&gaps, L"%sCh08:VolumeDirtyBit(Unknown)", gaps.len ? L"; " : L"");
            break;
        }
    }
    if (s->dimm_count == 0) wdi_sb_appendf(&gaps, L"%sCh05:SMBIOS_DIMM(Unavailable)", gaps.len ? L"; " : L"");
    if (s->hvci_state < 0)  wdi_sb_appendf(&gaps, L"%sCh13:HVCI(Unavailable/Unsupported)", gaps.len ? L"; " : L"");
    if (gaps.len > 0) wdi_sb_appendf(out, L"  [FieldCompleteness] %s\r\n", wdi_sb_cstr(&gaps));
    wdi_sb_free(&gaps);
    wdi_sb_append(out, L"\r\n================================================================================\r\n");
    wdi_sb_appendf(out, L"%s\r\n", pick(lang, L"\x62A5\x544A\x7ED3\x675F", L"End of Report"));
    wdi_sb_append(out, L"[RAW UNREDACTED REPORT | \x539F\x59CB\x672A\x8131\x654F\x62A5\x544A] Contains real hostname, paths, serials, and network addresses. Do not share directly.\r\n");
    wdi_sb_append(out, L"================================================================================\r\n");
}

void wdi_generate_ai_brief(const WdiSnapshot *s, int is_en, WdiStrBuf *out) {
    wdi_sb_clear(out);
    wchar_t rt[48]; wdi_fmt_bytes(s->basic.ram_total_bytes, rt, 48);
    wdi_sb_appendf(out, L"### WinDevice-Inspector Legacy Brief (%s)\r\n", s->basic.computer_name);
    wdi_sb_appendf(out, L"- **OS**: %s Build %lu.%lu (%s)\r\n", s->basic.os_product, (unsigned long)s->basic.os_build, (unsigned long)s->basic.os_ubr, s->basic.os_arch);
    wdi_sb_appendf(out, L"- **CPU**: %s (%luT)\r\n", s->basic.cpu_name, (unsigned long)s->basic.cpu_logical_cores);
    wdi_sb_appendf(out, L"- **RAM**: %s (%u DIMMs)\r\n", rt, (unsigned)s->dimm_count);
    for (size_t i = 0; i < s->gpu_count; i++) {
        wchar_t vb[48] = L"N/A"; if (s->gpus[i].vram_bytes) wdi_fmt_bytes(s->gpus[i].vram_bytes, vb, 48);
        wdi_sb_appendf(out, L"- **GPU %u**: %s (VRAM %s, %s)\r\n", (unsigned)(i + 1), s->gpus[i].name, vb, s->gpus[i].driver_ver);
    }
    wdi_sb_appendf(out, L"- **Storage**: %u disk(s), %u volume(s)\r\n", (unsigned)s->disk_count, (unsigned)s->vol_count);
    wdi_sb_appendf(out, L"- **Events**: Minidump=%d (%s), WER=%d (%s), Total=%u\r\n",
                   s->minidump_count, wdi_status_name(s->minidump_status, is_en),
                   s->wer_count, wdi_status_name(s->wer_status, is_en), (unsigned)s->event_count);
    wdi_sb_appendf(out, L"- **Privilege**: %s | **PendingReboot**: %s\r\n",
                   s->is_elevated ? L"Administrator" : L"StandardUser",
                   s->pending_reboot == 1 ? L"Yes" : L"No");
}

/* Redaction helper: replaces exact literal token (case-insensitive) */
static void sb_replace_ci(WdiStrBuf *b, const wchar_t *needle, const wchar_t *repl) {
    if (!needle || wcslen(needle) < 3) return;
    size_t nlen = wcslen(needle);
    WdiStrBuf tmp; wdi_sb_init(&tmp);
    const wchar_t *p = wdi_sb_cstr(b);
    while (*p) {
        if (_wcsnicmp(p, needle, nlen) == 0) {
            wdi_sb_append(&tmp, repl);
            p += nlen;
        } else {
            wdi_sb_append_char(&tmp, *p++);
        }
    }
    wdi_sb_free(b);
    *b = tmp;
}

static int is_ident_char_w(wchar_t c) { return iswalnum(c) || c == L'_'; }

/* Word-boundary-aware replacement so short usernames like "win"/"dev"/"usb" never corrupt "Windows"/"USB" */
static void sb_replace_ci_word(WdiStrBuf *b, const wchar_t *needle, const wchar_t *repl) {
    if (!needle || wcslen(needle) < 2) return;
    size_t nlen = wcslen(needle);
    WdiStrBuf tmp; wdi_sb_init(&tmp);
    const wchar_t *base = wdi_sb_cstr(b);
    const wchar_t *p = base;
    while (*p) {
        int left_ok = (p == base || !is_ident_char_w(*(p - 1)));
        if (left_ok && _wcsnicmp(p, needle, nlen) == 0 && !is_ident_char_w(p[nlen])) {
            wdi_sb_append(&tmp, repl);
            p += nlen;
        } else {
            wdi_sb_append_char(&tmp, *p++);
        }
    }
    wdi_sb_free(b);
    *b = tmp;
}

static int is_common_word_username(const wchar_t *u) {
    static const wchar_t *const STOP[] = {
        L"SYSTEM", L"ADMIN", L"ADMINISTRATOR", L"USER", L"GUEST", L"DEFAULT", L"PUBLIC",
        L"HOME", L"WORK", L"DISK", L"HOST", L"MODE", L"READ", L"TRUE", L"FALSE", L"DATA",
        L"TEST", L"MAIN", L"INFO", L"NONE", L"AUTO", L"PORT", L"ROOT", L"NAME", L"PATH",
        L"TYPE", L"FILE", L"CODE", L"CORE", L"WIN", L"DEV", L"PRO", L"SYS", L"USB", L"MAC", NULL
    };
    for (int i = 0; STOP[i]; i++) {
        if (_wcsicmp(u, STOP[i]) == 0) return 1;
    }
    return 0;
}

static int is_serial_placeholder(const wchar_t *v) {
    if (!v || wcslen(v) < 4) return 1;
    static const wchar_t *const PH[] = {
        L"To be filled by O.E.M.", L"Default string", L"Unknown", L"None", L"N/A", L"00000000", NULL
    };
    for (int i = 0; PH[i]; i++) {
        if (_wcsicmp(v, PH[i]) == 0) return 1;
    }
    return 0;
}

static int has_version_context_before(const wchar_t *base, const wchar_t *pos) {
    /* Only inspect the immediately preceding label token (stop at whitespace/separator before another field) */
    const wchar_t *end = pos;
    while (end > base && (*(end - 1) == L' ' || *(end - 1) == L'\t' || *(end - 1) == L':' || *(end - 1) == L'=' || *(end - 1) == L'"' || *(end - 1) == L'\''))
        end--;
    if (end == base) return 0;
    const wchar_t *start = end;
    while (start > base && (is_ident_char_w(*(start - 1)) || *(start - 1) == L'/'))
        start--;
    size_t len = (size_t)(end - start);
    if (len == 0) return 0;
    if (len == 1 && (*start == L'v' || *start == L'V')) return 1;
    wchar_t tok[40];
    if (len >= 39) len = 38;
    memcpy(tok, start, len * sizeof(wchar_t));
    tok[len] = L'\0';
    return (wdi_wcontains_ci(tok, L"version") || wdi_wcontains_ci(tok, L"ver") ||
            wdi_wcontains_ci(tok, L"driver") || wdi_wcontains_ci(tok, L"build") ||
            wdi_wcontains_ci(tok, L"bios") || wdi_wcontains_ci(tok, L"firmware") ||
            wdi_wcontains_ci(tok, L"assembly"));
}

static int next_token_is_kv(const wchar_t *sp) {
    while (*sp == L' ' || *sp == L'\t') sp++;
    if (!iswalnum(*sp) && *sp != L'_') return 0;
    const wchar_t *t = sp;
    while (*t && (is_ident_char_w(*t) || *t == L'-')) t++;
    return (t > sp && (*t == L'=' || *t == L':'));
}

static void redact_kv_value(WdiStrBuf *b, const wchar_t *key, const wchar_t *repl, int skip_generic_users) {
    size_t klen = wcslen(key);
    WdiStrBuf tmp; wdi_sb_init(&tmp);
    const wchar_t *base = wdi_sb_cstr(b);
    const wchar_t *p = base;
    while (*p) {
        int left_ok = (p == base || !is_ident_char_w(*(p - 1)));
        if (left_ok && _wcsnicmp(p, key, klen) == 0 && (p[klen] == L'=' || p[klen] == L':')) {
            const wchar_t *v = p + klen + 1;
            wdi_sb_append_len(&tmp, p, klen + 1);
            while (*v == L' ' || *v == L'\t') wdi_sb_append_char(&tmp, *v++);
            const wchar_t *ve = v;
            while (*ve && *ve != L'\r' && *ve != L'\n' && *ve != L'|' && *ve != L',' && *ve != L';') {
                if ((*ve == L' ' || *ve == L'\t') && next_token_is_kv(ve))
                    break;
                ve++;
            }
            while (ve > v && (*(ve - 1) == L' ' || *(ve - 1) == L'\t')) ve--;
            size_t vlen = (size_t)(ve - v);
            wchar_t val_copy[128];
            if (vlen >= 127) vlen = 126;
            if (vlen > 0) memcpy(val_copy, v, vlen * sizeof(wchar_t));
            val_copy[vlen] = L'\0';
            if (vlen == 0 || _wcsicmp(val_copy, L"N/A") == 0 || _wcsicmp(val_copy, L"-") == 0 ||
                _wcsnicmp(val_copy, L"[REDACTED", 9) == 0 || _wcsnicmp(val_copy, L"<REDACTED", 9) == 0 ||
                (skip_generic_users && is_common_word_username(val_copy))) {
                wdi_sb_append_len(&tmp, v, (size_t)(ve - v));
            } else {
                wdi_sb_append(&tmp, repl);
            }
            p = ve;
            continue;
        }
        wdi_sb_append_char(&tmp, *p++);
    }
    wdi_sb_free(b);
    *b = tmp;
}

static void redact_url_creds(WdiStrBuf *b) {
    WdiStrBuf tmp; wdi_sb_init(&tmp);
    const wchar_t *p = wdi_sb_cstr(b);
    while (*p) {
        if (_wcsnicmp(p, L"://", 3) == 0) {
            wdi_sb_append_len(&tmp, p, 3);
            p += 3;
            const wchar_t *q = p;
            const wchar_t *colon = NULL, *at = NULL;
            while (*q && *q != L' ' && *q != L'\t' && *q != L'\r' && *q != L'\n' && *q != L'|' && *q != L'/') {
                if (*q == L':' && !colon) colon = q;
                if (*q == L'@') at = q;
                q++;
            }
            if (colon && at && colon > p && at > colon && _wcsnicmp(p, L"[REDACTED", 9) != 0 && _wcsnicmp(p, L"<REDACTED", 9) != 0) {
                wdi_sb_append(&tmp, L"[REDACTED_CRED]@");
                p = at + 1;
                continue;
            }
            continue;
        }
        wdi_sb_append_char(&tmp, *p++);
    }
    wdi_sb_free(b);
    *b = tmp;
}

static int is_ipv4_char(wchar_t c) { return (c >= L'0' && c <= L'9') || c == L'.'; }
static int is_hex_w(wchar_t c) { return (c >= L'0' && c <= L'9') || (c >= L'a' && c <= L'f') || (c >= L'A' && c <= L'F'); }

static int is_generic_user_dir(const wchar_t *name, size_t nlen) {
    if (nlen == 0) return 1;
    static const wchar_t *const SKIP[] = {
        L"Public", L"Default", L"Default User", L"All Users", L"[USER]", L"<USER>", NULL
    };
    for (int i = 0; SKIP[i]; i++) {
        if (wcslen(SKIP[i]) == nlen && _wcsnicmp(name, SKIP[i], nlen) == 0) return 1;
    }
    return 0;
}

static void redact_generic_user_paths(WdiStrBuf *b) {
    WdiStrBuf tmp; wdi_sb_init(&tmp);
    const wchar_t *p = wdi_sb_cstr(b);
    while (*p) {
        size_t pfx = 0;
        if (_wcsnicmp(p, L"\\Users\\", 7) == 0) pfx = 7;
        else if (_wcsnicmp(p, L"\\Documents and Settings\\", 24) == 0) pfx = 24;
        if (pfx > 0) {
            const wchar_t *u_start = p + pfx;
            const wchar_t *u_end = u_start;
            while (*u_end && *u_end != L'\\' && *u_end != L'/' && *u_end != L'"' &&
                   *u_end != L'\'' && *u_end != L' ' && *u_end != L'\r' && *u_end != L'\n' &&
                   *u_end != L'|' && *u_end != L')' && *u_end != L']') u_end++;
            size_t ulen = (size_t)(u_end - u_start);
            if (ulen >= 2 && (*u_end == L'\\' || *u_end == L'/') && !is_generic_user_dir(u_start, ulen)) {
                wdi_sb_append_len(&tmp, p, pfx);
                wdi_sb_append(&tmp, L"[USER]");
                p = u_end;
                continue;
            }
        }
        wdi_sb_append_char(&tmp, *p++);
    }
    wdi_sb_free(b);
    *b = tmp;
}

static int is_pnp_prefix_tok(const wchar_t *p, size_t *out_len) {
    static const wchar_t *const PFX[] = {
        L"PCI\\", L"USB\\", L"HID\\", L"DISPLAY\\", L"SWD\\", L"HDAUDIO\\",
        L"ACPI\\", L"SCSI\\", L"IDE\\", L"BTHENUM\\", L"MMDEVAPI\\",
        L"USBSTOR\\", L"STORAGE\\", L"BTH\\", L"BTHLE\\", L"BTHLEDEVICE\\",
        L"WPDBUSENUMROOT\\", L"UMB\\", L"VMBUS\\", L"ROOT\\", L"PRINTENUM\\", NULL
    };
    for (int i = 0; PFX[i]; i++) {
        size_t l = wcslen(PFX[i]);
        if (_wcsnicmp(p, PFX[i], l) == 0) { *out_len = l; return 1; }
    }
    return 0;
}

static void redact_pnp_instance_suffixes(WdiStrBuf *b) {
    WdiStrBuf tmp; wdi_sb_init(&tmp);
    const wchar_t *base = wdi_sb_cstr(b);
    const wchar_t *p = base;
    while (*p) {
        size_t pfx_len = 0;
        int at_bound = (p == base || (!iswalnum(*(p - 1)) && *(p - 1) != L'_' && *(p - 1) != L'\\'));
        if (at_bound && is_pnp_prefix_tok(p, &pfx_len)) {
            const wchar_t *dev_start = p + pfx_len;
            const wchar_t *slash2 = dev_start;
            while (*slash2 && *slash2 != L'\\' && !iswspace(*slash2) &&
                   *slash2 != L'|' && *slash2 != L'"' && *slash2 != L'\'' && *slash2 != L',' && *slash2 != L';') {
                slash2++;
            }
            if (*slash2 == L'\\' && slash2 > dev_start) {
                const wchar_t *inst_start = slash2 + 1;
                const wchar_t *inst_end = inst_start;
                while (*inst_end && !iswspace(*inst_end) && *inst_end != L'|' && *inst_end != L'"' &&
                       *inst_end != L'\'' && *inst_end != L',' && *inst_end != L';' && *inst_end != L')' && *inst_end != L']') {
                    inst_end++;
                }
                size_t ilen = (size_t)(inst_end - inst_start);
                if ((ilen >= 4 && wcschr(inst_start, L'&') != NULL) || ilen >= 8) {
                    if (_wcsnicmp(inst_start, L"[REDACTED", 9) != 0 &&
                        !(_wcsnicmp(inst_start, L"Root", 4) == 0 && ilen == 4)) {
                        wdi_sb_append_len(&tmp, p, (size_t)(inst_start - p));
                        wdi_sb_append(&tmp, L"[REDACTED_PNP_ID]");
                        p = inst_end;
                        continue;
                    }
                }
            }
        }
        wdi_sb_append_char(&tmp, *p++);
    }
    wdi_sb_free(b);
    *b = tmp;
}

void wdi_redact_text(const wchar_t *src, const WdiSettings *cfg, const WdiSnapshot *s, WdiStrBuf *out) {
    wdi_sb_clear(out);
    if (!src) return;
    wdi_sb_append(out, src);
    if (!cfg) return;

    if (cfg->redact_hostname && s && s->basic.computer_name[0]) {
        sb_replace_ci_word(out, s->basic.computer_name, L"[REDACTED_HOST]");
    }
    if (cfg->redact_paths || cfg->redact_hostname || cfg->redact_ipv4) {
        redact_url_creds(out);
        redact_kv_value(out, L"ProxyPassword", L"[REDACTED_CRED]", 0);
        redact_kv_value(out, L"ProxyPass", L"[REDACTED_CRED]", 0);
    }
    if (cfg->redact_serials && s) {
        if (!is_serial_placeholder(s->basic.mobo_serial))
            sb_replace_ci(out, s->basic.mobo_serial, L"[REDACTED_SERIAL]");
        if (!is_serial_placeholder(s->basic.sys_serial))
            sb_replace_ci(out, s->basic.sys_serial, L"[REDACTED_SERIAL]");
        for (size_t i = 0; i < s->disk_count; i++) {
            if (!is_serial_placeholder(s->disks[i].serial))
                sb_replace_ci(out, s->disks[i].serial, L"[REDACTED_SERIAL]");
        }
        for (size_t i = 0; i < s->dimm_count; i++) {
            if (!is_serial_placeholder(s->dimms[i].serial))
                sb_replace_ci(out, s->dimms[i].serial, L"[REDACTED_SERIAL]");
        }
        for (size_t i = 0; i < s->display_count; i++) {
            if (!is_serial_placeholder(s->displays[i].edid_serial))
                sb_replace_ci(out, s->displays[i].edid_serial, L"[REDACTED_SERIAL]");
        }
    }
    if (cfg->redact_paths) {
        if (s && s->portable_root[0]) {
            wchar_t long_root[MAX_PATH];
            DWORD lrn = GetLongPathNameW(s->portable_root, long_root, MAX_PATH);
            if (lrn > 0 && lrn < MAX_PATH && _wcsicmp(long_root, s->portable_root) != 0)
                sb_replace_ci(out, long_root, L"[REDACTED_PORTABLE_ROOT]");
            sb_replace_ci(out, s->portable_root, L"[REDACTED_PORTABLE_ROOT]");
        }
        wchar_t user[128] = L""; DWORD ul = 128;
        if (GetUserNameW(user, &ul) && wcslen(user) >= 2 && !is_common_word_username(user)) {
            sb_replace_ci_word(out, user, L"[USER]");
        }
        redact_kv_value(out, L"User", L"[USER]", 1);
        redact_kv_value(out, L"UserName", L"[USER]", 1);
        redact_kv_value(out, L"Owner", L"[USER]", 1);
        redact_generic_user_paths(out);
    }
    if (cfg->redact_pnp) {
        redact_pnp_instance_suffixes(out);
    }
    if (cfg->redact_mac || cfg->redact_hostname) {
        redact_kv_value(out, L"SSID", L"[REDACTED_SSID]", 0);
    }
    /* Pattern-based MAC & IPv4 redaction (NEVER touches IPv6 per TASK-0003-AUDIT-R7!) */
    if (cfg->redact_mac || cfg->redact_ipv4) {
        WdiStrBuf tmp; wdi_sb_init(&tmp);
        const wchar_t *base = wdi_sb_cstr(out);
        const wchar_t *p = base;
        while (*p) {
            int mac_left_ok = (p == base || !is_hex_w(*(p - 1)));
            if (cfg->redact_mac && mac_left_ok && wcslen(p) >= 17 &&
                is_hex_w(p[0]) && is_hex_w(p[1]) && (p[2] == L':' || p[2] == L'-') &&
                is_hex_w(p[3]) && is_hex_w(p[4]) && p[5] == p[2] &&
                is_hex_w(p[6]) && is_hex_w(p[7]) && p[8] == p[2] &&
                is_hex_w(p[9]) && is_hex_w(p[10]) && p[11] == p[2] &&
                is_hex_w(p[12]) && is_hex_w(p[13]) && p[14] == p[2] &&
                is_hex_w(p[15]) && is_hex_w(p[16]) && !is_hex_w(p[17])) {
                wdi_sb_append(&tmp, L"[REDACTED_MAC]");
                p += 17;
                continue;
            }
            if (cfg->redact_ipv4 && (p[0] >= L'0' && p[0] <= L'9') &&
                (p == base || (!is_ipv4_char(*(p - 1)) && *(p - 1) != L':'))) {
                const wchar_t *q = p;
                int octs = 0, ok = 1;
                unsigned vals[4] = {0};
                for (int o = 0; o < 4; o++) {
                    if (!(*q >= L'0' && *q <= L'9')) { ok = 0; break; }
                    unsigned v = 0; int digits = 0;
                    while (*q >= L'0' && *q <= L'9' && digits < 4) { v = v * 10 + (*q - L'0'); q++; digits++; }
                    if (digits == 0 || digits > 3 || v > 255) { ok = 0; break; }
                    vals[o] = v; octs++;
                    if (o < 3) { if (*q != L'.') { ok = 0; break; } q++; }
                }
                if (ok && octs == 4 && !is_ipv4_char(*q)) {
                    /* Preserve loopback 127.0.0.1, wildcard 0.0.0.0, and version-number contexts verbatim */
                    if ((vals[0] == 127 && vals[1] == 0 && vals[2] == 0 && vals[3] == 1) ||
                        (vals[0] == 0 && vals[1] == 0 && vals[2] == 0 && vals[3] == 0) ||
                        has_version_context_before(base, p)) {
                        wdi_sb_append_len(&tmp, p, (size_t)(q - p));
                    } else {
                        wdi_sb_append(&tmp, L"[REDACTED_IPV4]");
                    }
                    p = q;
                    continue;
                }
            }
            wdi_sb_append_char(&tmp, *p++);
        }
        wdi_sb_free(out);
        *out = tmp;
    }
}

int wdi_save_raw_report(WdiSnapshot *s, const WdiSettings *cfg, wchar_t err_buf[256]) {
    if (!s || !cfg) return 0;
    wchar_t rep_dir[MAX_PATH];
    _snwprintf(rep_dir, MAX_PATH, L"%s\\Reports", cfg->portable_root);
    rep_dir[MAX_PATH - 1] = L'\0';
    CreateDirectoryW(cfg->portable_root, NULL);
    CreateDirectoryW(rep_dir, NULL);

    wchar_t mode_tok[32];
    wdi_sanitize_filename_token(s->mode_name, mode_tok, 32);

    wchar_t full_path[MAX_PATH];
    _snwprintf(full_path, MAX_PATH, L"%s\\WDI %s %s.txt", rep_dir, mode_tok, s->started_local);
    full_path[MAX_PATH - 1] = L'\0';

    if (!wdi_path_is_inside_root(cfg->portable_root, full_path) || wdi_path_has_reparse_in_chain(cfg->portable_root, full_path)) {
        wdi_wcopy(err_buf, 256, L"Blocked: report output path escapes portable root or contains ReparsePoint");
        return 0;
    }

    WdiStrBuf txt; wdi_sb_init(&txt);
    wdi_generate_txt_report(s, cfg->report_lang, &txt);
    wchar_t sha[65] = L"";
    int ok = wdi_write_utf8_bom_file_atomic_in_root(cfg->portable_root, full_path, wdi_sb_cstr(&txt), sha, err_buf, 256);
    wdi_sb_free(&txt);
    if (!ok) {
        if (!err_buf[0]) { _snwprintf(err_buf, 256, L"Write raw report failed (Win32=%lu)", GetLastError()); err_buf[255] = L'\0'; }
        return 0;
    }
    wdi_wcopy(s->last_report_path, MAX_PATH, full_path);
    wdi_wcopy(s->last_report_sha256, 65, sha);
    return 1;
}

int wdi_save_shareable_report(WdiSnapshot *s, const WdiSettings *cfg, wchar_t err_buf[256]) {
    if (!s || !cfg) return 0;
    const wchar_t *src_path = s->last_report_path;
    wchar_t *raw = NULL; size_t rlen = 0; DWORD rerr = 0;
    WdiStrBuf gen_raw; wdi_sb_init(&gen_raw);
    const wchar_t *source_text = NULL;
    if (src_path[0] && wdi_path_is_inside_root(cfg->portable_root, src_path)) {
        HANDLE sh = INVALID_HANDLE_VALUE; wchar_t rbuf[256] = L"";
        if (wdi_safe_open_read_file_in_root(cfg->portable_root, src_path, &sh, rbuf, 256)) {
            if (wdi_read_text_file_from_handle(sh, &raw, &rlen, &rerr) && raw)
                source_text = raw;
            CloseHandle(sh);
        }
    }
    if (!source_text && s->is_imported_report && s->imported_text) {
        source_text = s->imported_text;
    } else if (!source_text) {
        wdi_generate_txt_report(s, cfg->report_lang, &gen_raw);
        source_text = wdi_sb_cstr(&gen_raw);
    }

    wchar_t share_dir[MAX_PATH];
    _snwprintf(share_dir, MAX_PATH, L"%s\\Reports\\Shareable", cfg->portable_root);
    share_dir[MAX_PATH - 1] = L'\0';
    wchar_t rep_dir[MAX_PATH];
    _snwprintf(rep_dir, MAX_PATH, L"%s\\Reports", cfg->portable_root);
    rep_dir[MAX_PATH - 1] = L'\0';

    if (!wdi_path_is_inside_root(cfg->portable_root, share_dir) ||
        wdi_path_has_reparse_in_chain(cfg->portable_root, rep_dir) ||
        wdi_path_has_reparse_in_chain(cfg->portable_root, share_dir)) {
        wdi_sb_free(&gen_raw);
        if (raw) free(raw);
        wdi_wcopy(err_buf, 256, L"Blocked: shareable output directory escapes portable root or contains ReparsePoint");
        return 0;
    }
    CreateDirectoryW(cfg->portable_root, NULL);
    CreateDirectoryW(rep_dir, NULL);
    CreateDirectoryW(share_dir, NULL);

    wchar_t mode_tok[32];
    wdi_sanitize_filename_token(s->mode_name[0] ? s->mode_name : L"Share", mode_tok, 32);
    SYSTEMTIME st; GetLocalTime(&st);
    wchar_t ts[48]; wdi_fmt_sys_time_iso(&st, ts, 48);
    wchar_t full_path[MAX_PATH];
    _snwprintf(full_path, MAX_PATH, L"%s\\WDI %s %s_Shareable.txt", share_dir, mode_tok, ts);
    full_path[MAX_PATH - 1] = L'\0';

    /* Strip raw report's leading unredacted warning line and its trailing separator bar so shareable copy has one unambiguous notice banner. */
    const wchar_t *clean_source = source_text;
    if (clean_source && wcsncmp(clean_source, L"[RAW UNREDACTED REPORT", 22) == 0) {
        const wchar_t *nl = wcschr(clean_source, L'\n');
        if (nl) {
            clean_source = nl + 1;
            if (wcsncmp(clean_source, L"====", 4) == 0) {
                const wchar_t *nl2 = wcschr(clean_source, L'\n');
                if (nl2) clean_source = nl2 + 1;
            }
        }
    }
    WdiStrBuf red; wdi_sb_init(&red);
    wdi_redact_text(clean_source, cfg, s, &red);
    static const wchar_t *const NOTICE =
        L"================================================================================\r\n"
        L"[SHAREABLE COPY NOTICE | \x8131\x654F\x5206\x4EAB\x526F\x672C\x58F0\x660E]\r\n"
        L"Original raw report is preserved untouched separately.\r\n"
        L"IPv6 Auto-Redaction: DISABLED (review IPv6 addresses manually before sharing).\r\n"
        L"WARNING / \x8B66\x544A: This copy may still contain unredacted IPv6 addresses.\r\n"
        L"================================================================================\r\n";
    WdiStrBuf final_out; wdi_sb_init(&final_out);
    wdi_sb_append(&final_out, NOTICE);
    wdi_sb_append(&final_out, wdi_sb_cstr(&red));
    wchar_t sha[65] = L"";
    int ok = wdi_write_utf8_bom_file_atomic_in_root(cfg->portable_root, full_path, wdi_sb_cstr(&final_out), sha, err_buf, 256);
    wdi_sb_free(&final_out); wdi_sb_free(&red); wdi_sb_free(&gen_raw);
    if (raw) free(raw);
    if (!ok) {
        if (!err_buf[0]) { _snwprintf(err_buf, 256, L"Write shareable report failed (Win32=%lu)", GetLastError()); err_buf[255] = L'\0'; }
        return 0;
    }
    wdi_wcopy(s->last_share_path, MAX_PATH, full_path);
    wdi_wcopy(s->last_share_sha256, 65, sha);
    return 1;
}

static int cmp_hist_desc(const void *a, const void *b) {
    const WdiHistoryEntry *ha = (const WdiHistoryEntry *)a;
    const WdiHistoryEntry *hb = (const WdiHistoryEntry *)b;
    int c = _wcsicmp(hb->time_utc, ha->time_utc);
    if (c != 0) return c;
    return _wcsicmp(hb->filename, ha->filename);
}

int wdi_scan_history(const wchar_t *portable_root, WdiHistoryEntry **out_list, size_t *out_count) {
    *out_list = NULL; *out_count = 0;
    wchar_t rep_dir[MAX_PATH], pat[MAX_PATH];
    _snwprintf(rep_dir, MAX_PATH, L"%s\\Reports", portable_root);
    rep_dir[MAX_PATH - 1] = L'\0';
    if (wdi_path_has_reparse_in_chain(portable_root, rep_dir)) return 0;
    _snwprintf(pat, MAX_PATH, L"%s\\*.txt", rep_dir);
    pat[MAX_PATH - 1] = L'\0';
    WIN32_FIND_DATAW fd;
    HANDLE hf = FindFirstFileW(pat, &fd);
    if (hf == INVALID_HANDLE_VALUE) return 1;
    WdiHistoryEntry *list = NULL; size_t cnt = 0, cap = 0;
    do {
        if (fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) continue;
        if (fd.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) continue;
        WdiHistoryEntry *e = WDI_PUSH(list, cnt, cap, WdiHistoryEntry);
        if (!e) break;
        wdi_wcopy(e->filename, MAX_PATH, fd.cFileName);
        _snwprintf(e->full_path, MAX_PATH, L"%s\\%s", rep_dir, fd.cFileName);
        e->full_path[MAX_PATH - 1] = L'\0';
        wdi_wcopy(e->mode, 32, wdi_wcontains_ci(fd.cFileName, L"Targeted") ? L"Targeted" : L"FullScan");
        wdi_wcopy(e->privilege, 32, L"Report");
        e->size_bytes = ((unsigned long long)fd.nFileSizeHigh << 32) | fd.nFileSizeLow;
        wdi_fmt_filetime_local(&fd.ftLastWriteTime, e->time_utc, 40);
    } while (FindNextFileW(hf, &fd));
    FindClose(hf);
    if (cnt > 1) qsort(list, cnt, sizeof(WdiHistoryEntry), cmp_hist_desc);
    *out_list = list; *out_count = cnt;
    return 1;
}

/* ---------------- Order- & Multiplicity-Aware Sequence Diff (LCS DP) ---------------- */
static wchar_t **split_lines(const wchar_t *text, size_t *out_n) {
    *out_n = 0;
    if (!text) return NULL;
    size_t cap = 64, cnt = 0;
    wchar_t **lines = (wchar_t **)malloc(cap * sizeof(wchar_t *));
    if (!lines) return NULL;
    const wchar_t *p = text;
    if (*p == 0xFEFF) p++; /* Strip BOM */
    for (;;) {
        const wchar_t *start = p;
        while (*p && *p != L'\r' && *p != L'\n') p++;
        size_t len = (size_t)(p - start);
        if (cnt >= cap) {
            cap *= 2;
            wchar_t **nl = (wchar_t **)realloc(lines, cap * sizeof(wchar_t *));
            if (!nl) break;
            lines = nl;
        }
        wchar_t *ln = (wchar_t *)malloc((len + 1) * sizeof(wchar_t));
        if (!ln) break;
        if (len > 0) memcpy(ln, start, len * sizeof(wchar_t));
        ln[len] = L'\0';
        lines[cnt++] = ln;
        if (*p == L'\r' && *(p + 1) == L'\n') p += 2;
        else if (*p == L'\r' || *p == L'\n') p++;
        else break;
        if (*p == L'\0') break;
    }
    *out_n = cnt;
    return lines;
}

static void free_lines(wchar_t **lines, size_t n) {
    if (!lines) return;
    for (size_t i = 0; i < n; i++) free(lines[i]);
    free(lines);
}

static uint64_t fnv1a_w(const wchar_t *s) {
    uint64_t h = 14695981039346656037ULL;
    for (; *s; s++) { h ^= (uint64_t)(uint16_t)*s; h *= 1099511628211ULL; }
    return h;
}

int wdi_diff_texts(const wchar_t *text_a, const wchar_t *text_b, WdiStrBuf *out_diff,
                   int *out_added, int *out_removed, int *out_unchanged) {
    wdi_sb_clear(out_diff);
    int added = 0, removed = 0, unchanged = 0;
    size_t na = 0, nb = 0;
    wchar_t **a = split_lines(text_a, &na);
    wchar_t **b = split_lines(text_b, &nb);

    size_t pre = 0;
    while (pre < na && pre < nb && wcscmp(a[pre], b[pre]) == 0) pre++;
    size_t suf = 0;
    while (suf < na - pre && suf < nb - pre && wcscmp(a[na - 1 - suf], b[nb - 1 - suf]) == 0) suf++;
    size_t ma = na - pre - suf;
    size_t mb = nb - pre - suf;
    unchanged += (int)(pre + suf);

    if (ma == 0 && mb == 0) {
        wdi_sb_append(out_diff, L"(Files are identical — 0 differences)\r\n");
    } else if (ma * mb <= 4000000u) {
        size_t cols = mb + 1;
        uint64_t *ha = (uint64_t *)malloc(ma * sizeof(uint64_t));
        uint64_t *hb = (uint64_t *)malloc(mb * sizeof(uint64_t));
        int *dp = (int *)calloc((ma + 1) * cols, sizeof(int));
        if (dp && ha && hb) {
            for (size_t i = 0; i < ma; i++) ha[i] = fnv1a_w(a[pre + i]);
            for (size_t j = 0; j < mb; j++) hb[j] = fnv1a_w(b[pre + j]);
            for (size_t i = ma; i-- > 0; ) {
                for (size_t j = mb; j-- > 0; ) {
                    if (ha[i] == hb[j] && wcscmp(a[pre + i], b[pre + j]) == 0)
                        dp[i * cols + j] = dp[(i + 1) * cols + (j + 1)] + 1;
                    else {
                        int d1 = dp[(i + 1) * cols + j];
                        int d2 = dp[i * cols + (j + 1)];
                        dp[i * cols + j] = d1 > d2 ? d1 : d2;
                    }
                }
            }
            size_t i = 0, j = 0;
            while (i < ma && j < mb) {
                if (ha[i] == hb[j] && wcscmp(a[pre + i], b[pre + j]) == 0) {
                    unchanged++; i++; j++;
                } else if (dp[(i + 1) * cols + j] >= dp[i * cols + (j + 1)]) {
                    wdi_sb_appendf(out_diff, L"- %s\r\n", a[pre + i]);
                    removed++; i++;
                } else {
                    wdi_sb_appendf(out_diff, L"+ %s\r\n", b[pre + j]);
                    added++; j++;
                }
            }
            while (i < ma) { wdi_sb_appendf(out_diff, L"- %s\r\n", a[pre + i++]); removed++; }
            while (j < mb) { wdi_sb_appendf(out_diff, L"+ %s\r\n", b[pre + j++]); added++; }
        }
        if (ha) free(ha);
        if (hb) free(hb);
        if (dp) free(dp);
    } else {
        wdi_sb_append(out_diff, L"(Large changed span — emitted sequentially preserving order)\r\n");
        for (size_t i = 0; i < ma; i++) { wdi_sb_appendf(out_diff, L"- %s\r\n", a[pre + i]); removed++; }
        for (size_t j = 0; j < mb; j++) { wdi_sb_appendf(out_diff, L"+ %s\r\n", b[pre + j]); added++; }
    }

    free_lines(a, na);
    free_lines(b, nb);
    if (out_added) *out_added = added;
    if (out_removed) *out_removed = removed;
    if (out_unchanged) *out_unchanged = unchanged;
    return 1;
}

int wdi_diff_files_in_root(const wchar_t *root_dir, const wchar_t *path_a, const wchar_t *path_b,
                           WdiStrBuf *out_diff, wchar_t err_buf[256]) {
    /* Read directly from validated open handles — eliminates close-then-reopen TOCTOU window! */
    HANDLE ha = INVALID_HANDLE_VALUE, hb = INVALID_HANDLE_VALUE;
    if (!wdi_safe_open_read_file_in_root(root_dir, path_a, &ha, err_buf, 256)) return 0;
    wchar_t *ta = NULL, *tb = NULL; size_t la = 0, lb = 0; DWORD ea = 0, eb = 0;
    int ok_a = wdi_read_text_file_from_handle(ha, &ta, &la, &ea);
    CloseHandle(ha);
    if (!ok_a) {
        wdi_format_win32_error(ea, 1, err_buf, 256);
        return 0;
    }
    if (!wdi_safe_open_read_file_in_root(root_dir, path_b, &hb, err_buf, 256)) {
        free(ta);
        return 0;
    }
    int ok_b = wdi_read_text_file_from_handle(hb, &tb, &lb, &eb);
    CloseHandle(hb);
    if (!ok_b) {
        free(ta);
        wdi_format_win32_error(eb, 1, err_buf, 256);
        return 0;
    }
    int add = 0, rem = 0, unc = 0;
    WdiStrBuf body; wdi_sb_init(&body);
    wdi_diff_texts(ta, tb, &body, &add, &rem, &unc);
    wdi_sb_clear(out_diff);
    wdi_sb_appendf(out_diff, L"Diff Summary: +%d added, -%d removed, %d unchanged\r\n", add, rem, unc);
    wdi_sb_append(out_diff, L"--------------------------------------------------------------------------------\r\n");
    wdi_sb_append(out_diff, wdi_sb_cstr(&body));
    wdi_sb_free(&body);
    free(ta); free(tb);
    return 1;
}

static void push_hit(WdiSearchHit *out, size_t max_hits, size_t *cnt,
                     int page_id, int item_idx, const wchar_t *mod,
                     const wchar_t *title, const wchar_t *snippet) {
    if (*cnt >= max_hits) return;
    WdiSearchHit *h = &out[(*cnt)++];
    h->page_id = page_id;
    h->item_index = item_idx;
    wdi_wcopy(h->module, 32, mod);
    wdi_wcopy(h->title, 128, title);
    wdi_wcopy(h->snippet, 192, snippet);
}

size_t wdi_global_search(const WdiSnapshot *s, const wchar_t *query, int is_en,
                         WdiSearchHit *out_hits, size_t max_hits) {
    if (!s || !query || !query[0] || !out_hits || max_hits == 0) return 0;
    size_t cnt = 0;
    /* Page IDs match res/resource.h: 0=Overview, 1=Runtimes, 3=Events, 4=Health,
       5=Memory, 6=Devices, 7=Storage, 8=Displays, 9=Audio, 10=Network */
    if (wdi_wcontains_ci(s->basic.cpu_name, query) || wdi_wcontains_ci(s->basic.cpu_identifier, query))
        push_hit(out_hits, max_hits, &cnt, 0, -1, is_en ? L"Overview" : L"\x7CFB\x7EDF\x6982\x8FF0", L"CPU", s->basic.cpu_name);
    if (wdi_wcontains_ci(s->basic.os_product, query) || wdi_wcontains_ci(s->basic.computer_name, query))
        push_hit(out_hits, max_hits, &cnt, 0, -1, is_en ? L"Overview" : L"\x7CFB\x7EDF\x6982\x8FF0", L"OS / Host", s->basic.os_product);
    if (wdi_wcontains_ci(s->basic.mobo_product, query) || wdi_wcontains_ci(s->basic.mobo_vendor, query) || wdi_wcontains_ci(s->basic.bios_version, query))
        push_hit(out_hits, max_hits, &cnt, 0, -1, is_en ? L"Overview" : L"\x7CFB\x7EDF\x6982\x8FF0", L"Motherboard / BIOS", s->basic.mobo_product);
    for (size_t i = 0; i < s->gpu_count && cnt < max_hits; i++) {
        if (wdi_wcontains_ci(s->gpus[i].name, query) || wdi_wcontains_ci(s->gpus[i].vendor, query) || wdi_wcontains_ci(s->gpus[i].pnp_id, query))
            push_hit(out_hits, max_hits, &cnt, 0, -1, is_en ? L"Overview" : L"\x7CFB\x7EDF\x6982\x8FF0", s->gpus[i].name, s->gpus[i].pcie_link);
    }
    for (size_t i = 0; i < s->dimm_count && cnt < max_hits; i++) {
        if (wdi_wcontains_ci(s->dimms[i].manufacturer, query) || wdi_wcontains_ci(s->dimms[i].part_number, query) || wdi_wcontains_ci(s->dimms[i].slot, query))
            push_hit(out_hits, max_hits, &cnt, 5, (int)i, is_en ? L"Memory" : L"\x5185\x5B58\x6A21\x5757", s->dimms[i].slot, s->dimms[i].part_number);
    }
    for (size_t i = 0; i < s->disk_count && cnt < max_hits; i++) {
        if (wdi_wcontains_ci(s->disks[i].model, query) || wdi_wcontains_ci(s->disks[i].bus_type, query) || wdi_wcontains_ci(s->disks[i].drive_letters, query))
            push_hit(out_hits, max_hits, &cnt, 7, (int)i, is_en ? L"Storage" : L"\x5B58\x50A8\x4E0E SMART", s->disks[i].model, s->disks[i].bus_type);
    }
    for (size_t i = 0; i < s->display_count && cnt < max_hits; i++) {
        if (wdi_wcontains_ci(s->displays[i].edid_model, query) || wdi_wcontains_ci(s->displays[i].monitor_name, query) || wdi_wcontains_ci(s->displays[i].edid_mfr, query))
            push_hit(out_hits, max_hits, &cnt, 8, (int)i, is_en ? L"Displays" : L"\x663E\x793A\x5668", s->displays[i].edid_model[0] ? s->displays[i].edid_model : s->displays[i].monitor_name, s->displays[i].timing_summary);
    }
    for (size_t i = 0; i < s->audio_count && cnt < max_hits; i++) {
        if (wdi_wcontains_ci(s->audio[i].name, query) || wdi_wcontains_ci(s->audio[i].driver_or_ctrl, query) || wdi_wcontains_ci(s->audio[i].endpoint_id, query))
            push_hit(out_hits, max_hits, &cnt, 9, (int)i, is_en ? L"Audio" : L"\x97F3\x9891\x4E0E\x5916\x8BBE", s->audio[i].name, s->audio[i].state);
    }
    for (size_t i = 0; i < s->adapter_count && cnt < max_hits; i++) {
        if (wdi_wcontains_ci(s->adapters[i].name, query) || wdi_wcontains_ci(s->adapters[i].desc, query) || wdi_wcontains_ci(s->adapters[i].ipv4, query))
            push_hit(out_hits, max_hits, &cnt, 10, (int)i, is_en ? L"Network" : L"\x7F51\x7EDC\x4E0E\x8FDE\x63A5", s->adapters[i].name, s->adapters[i].desc);
    }
    for (size_t i = 0; i < s->conn_count && cnt < max_hits; i++) {
        if (wdi_wcontains_ci(s->conns[i].proc_name, query) || wdi_wcontains_ci(s->conns[i].local_ep, query) || wdi_wcontains_ci(s->conns[i].remote_ep, query))
            push_hit(out_hits, max_hits, &cnt, 10, -1, is_en ? L"Network" : L"\x7F51\x7EDC\x4E0E\x8FDE\x63A5", s->conns[i].proc_name[0] ? s->conns[i].proc_name : s->conns[i].proto, s->conns[i].local_ep);
    }
    for (size_t i = 0; i < s->pnp_count && cnt < max_hits; i++) {
        if (wdi_wcontains_ci(s->pnp[i].name, query) || wdi_wcontains_ci(s->pnp[i].class_name, query) || wdi_wcontains_ci(s->pnp[i].instance_id, query))
            push_hit(out_hits, max_hits, &cnt, 6, -1, is_en ? L"PnP" : L"PnP \x8BBE\x5907", s->pnp[i].name, s->pnp[i].class_name);
    }
    for (size_t i = 0; i < s->runtime_count && cnt < max_hits; i++) {
        if (wdi_wcontains_ci(s->runtimes[i].name, query) || wdi_wcontains_ci(s->runtimes[i].version, query) || wdi_wcontains_ci(s->runtimes[i].category, query))
            push_hit(out_hits, max_hits, &cnt, 1, -1, is_en ? L"Runtimes" : L"\x8FD0\x884C\x5E93", s->runtimes[i].name, s->runtimes[i].version);
    }
    for (size_t i = 0; i < s->health_count && cnt < max_hits; i++) {
        if (wdi_wcontains_ci(s->health[i].name, query) || wdi_wcontains_ci(s->health[i].summary, query))
            push_hit(out_hits, max_hits, &cnt, 4, -1, is_en ? L"Health" : L"\x542F\x52A8\x4E0E\x5065\x5EB7", s->health[i].name, s->health[i].status);
    }
    for (size_t i = 0; i < s->event_count && cnt < max_hits; i++) {
        if (wdi_wcontains_ci(s->events[i].provider, query) || wdi_wcontains_ci(s->events[i].message, query))
            push_hit(out_hits, max_hits, &cnt, 3, -1, is_en ? L"Events" : L"\x9519\x8BEF\x4E8B\x4EF6", s->events[i].provider, s->events[i].message);
    }
    return cnt;
}
