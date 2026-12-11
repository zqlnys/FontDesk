#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <wchar.h>

/* Font handles are created and used inside the selected process. No API hooks
   are installed. Only conventional text controls are changed. */
typedef struct {
    WCHAR face[32];
    DWORD redraw;
    DWORD restore;
} FONT_REQUEST;

typedef struct {
    HWND window;
    HFONT original;
    HFONT replacement;
} FONT_ENTRY;

static FONT_ENTRY entries[4096];
static DWORD entry_count;
static volatile LONG running;
static DWORD changed;
static DWORD deadline;
static FONT_REQUEST request;

static int supported(HWND window) {
    WCHAR name[128];
    GetClassNameW(window, name, 128);
    return !_wcsicmp(name,L"Static") || !_wcsicmp(name,L"Button") ||
        !_wcsicmp(name,L"Edit") || !_wcsicmp(name,L"ComboBox") ||
        !_wcsicmp(name,L"ListBox") || !_wcsicmp(name,L"SysListView32") ||
        !_wcsicmp(name,L"SysTreeView32") || !_wcsicmp(name,L"SysTabControl32") ||
        !_wcsicmp(name,L"msctls_statusbar32");
}

static BOOL CALLBACK update_control(HWND window, LPARAM ignored) {
    DWORD process_id;
    DWORD_PTR current = 0, result = 0;
    DWORD i;
    LOGFONTW font;
    HFONT created;
    if((LONG)(GetTickCount()-deadline)>0) return FALSE;
    GetWindowThreadProcessId(window, &process_id);
    if (process_id != GetCurrentProcessId() || !supported(window)) return TRUE;
    if (!SendMessageTimeoutW(window,WM_GETFONT,0,0,SMTO_ABORTIFHUNG,200,&current)) return TRUE;
    for (i=0; i<entry_count; i++) if(entries[i].window==window) break;
    if (i<entry_count && entries[i].replacement!=(HFONT)current) {
        DeleteObject(entries[i].replacement);
        entries[i].original=(HFONT)current;
        entries[i].replacement=NULL;
    }
    if (i==entry_count) {
        if(entry_count==4096) return TRUE;
        entries[i].window=window;
        entries[i].original=(HFONT)current;
        entries[i].replacement=NULL;
        entry_count++;
    }
    if (!GetObjectW((HFONT)current,sizeof(font),&font)) {
        if(!GetObjectW(GetStockObject(DEFAULT_GUI_FONT),sizeof(font),&font)) return TRUE;
    }
    lstrcpynW(font.lfFaceName,request.face,32);
    font.lfCharSet=DEFAULT_CHARSET;
    created=CreateFontIndirectW(&font);
    if(!created) return TRUE;
    if(!SendMessageTimeoutW(window,WM_SETFONT,(WPARAM)created,request.redraw!=0,SMTO_ABORTIFHUNG,200,&result)) {
        /* A timed-out receiver may still process the message. Keep the font
           alive for process lifetime instead of freeing a possibly used HFONT. */
        return TRUE;
    }
    if(entries[i].replacement) DeleteObject(entries[i].replacement);
    entries[i].replacement=created;
    changed++;
    return TRUE;
}

static BOOL CALLBACK update_top(HWND window, LPARAM ignored) {
    DWORD process_id;
    if((LONG)(GetTickCount()-deadline)>0) return FALSE;
    GetWindowThreadProcessId(window,&process_id);
    if(process_id!=GetCurrentProcessId()) return TRUE;
    update_control(window,0);
    EnumChildWindows(window,update_control,0);
    return TRUE;
}

__declspec(dllexport) DWORD WINAPI FontDeskApply(void *argument) {
    DWORD i;
    if(InterlockedCompareExchange(&running,1,0)) return 0x80000001;
    request=*(FONT_REQUEST *)argument;
    request.face[31]=0;
    changed=0;
    deadline=GetTickCount()+15000;
    if(request.restore) {
        for(i=0;i<entry_count;i++) {
            if((LONG)(GetTickCount()-deadline)>0) break;
            DWORD_PTR current=0,result=0;
            if(!IsWindow(entries[i].window)) {
                if(entries[i].replacement) DeleteObject(entries[i].replacement);
                entries[i].replacement=NULL;
                continue;
            }
            if(SendMessageTimeoutW(entries[i].window,WM_GETFONT,0,0,SMTO_ABORTIFHUNG,200,&current) &&
               (HFONT)current==entries[i].replacement &&
               SendMessageTimeoutW(entries[i].window,WM_SETFONT,(WPARAM)entries[i].original,
                    request.redraw!=0,SMTO_ABORTIFHUNG,200,&result)) {
                DeleteObject(entries[i].replacement);
                entries[i].replacement=NULL;
                changed++;
            }
        }
    } else {
        EnumWindows(update_top,0);
    }
    InterlockedExchange(&running,0);
    return changed;
}

BOOL WINAPI DllMain(HINSTANCE instance,DWORD reason,LPVOID reserved) {
    if(reason==DLL_PROCESS_ATTACH) DisableThreadLibraryCalls(instance);
    return TRUE;
}
