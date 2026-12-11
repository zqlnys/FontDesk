#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdio.h>

static HWND label;
static const char *output;
static LRESULT CALLBACK WindowProc(HWND window,UINT message,WPARAM wp,LPARAM lp) {
    if(message==WM_TIMER) {
        LOGFONTW font;
        char name[128];
        HFONT handle=(HFONT)SendMessageW(label,WM_GETFONT,0,0);
        if(GetObjectW(handle,sizeof(font),&font)) {
            FILE *file;
            int i;
            for(i=0;i<31 && font.lfFaceName[i];i++) name[i]=(char)font.lfFaceName[i];
            name[i]=0;
            file=fopen(output,"wb");
            if(file) {fputs(name,file);fclose(file);}
        }
        return 0;
    }
    if(message==WM_DESTROY) {PostQuitMessage(0);return 0;}
    return DefWindowProcW(window,message,wp,lp);
}

int main(int argc,char **argv) {
    WNDCLASSW wc={0};
    HWND window;
    HFONT font;
    MSG msg;
    if(argc!=2) return 1;
    output=argv[1];
    wc.lpfnWndProc=WindowProc;
    wc.hInstance=GetModuleHandleW(NULL);
    wc.lpszClassName=L"FontDeskFontFixture";
    RegisterClassW(&wc);
    window=CreateWindowW(wc.lpszClassName,L"FontDesk test",WS_OVERLAPPEDWINDOW,0,0,300,200,NULL,NULL,wc.hInstance,NULL);
    label=CreateWindowW(L"STATIC",L"Font test",WS_CHILD,10,10,200,30,window,NULL,wc.hInstance,NULL);
    font=CreateFontW(-14,0,0,0,400,0,0,0,DEFAULT_CHARSET,0,0,0,0,L"Arial");
    SendMessageW(label,WM_SETFONT,(WPARAM)font,0);
    SetTimer(window,1,50,NULL);
    while(GetMessageW(&msg,NULL,0,0)>0) {TranslateMessage(&msg);DispatchMessageW(&msg);}
    DeleteObject(font);
    return 0;
}
