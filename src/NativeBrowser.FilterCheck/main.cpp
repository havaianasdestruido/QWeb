#include <windows.h>
#include <string>
#include <msclr/marshal_cppstd.h>
#using <System.dll>
#using <System.Windows.Forms.dll>
#using "NativeBrowser.AdBlock.dll"
#using "NativeBrowser.Filtering.dll"

using namespace System;
using namespace NativeBrowser::AdBlock;
using namespace NativeBrowser::Filtering;
using namespace msclr::interop;

static HWND inputBox, resultLabel;

static void CheckUrl()
{
    int length = GetWindowTextLengthW(inputBox);
    std::wstring text(length + 1, L'\0');
    GetWindowTextW(inputBox, &text[0], length + 1);
    text.resize(length);
    try
    {
        String^ value = gcnew String(text.c_str());
        Uri^ uri = gcnew Uri(value);
        FilterDecision^ result = AdBlockService::Shared->Check(uri, uri, ResourceKind::Other);
        String^ message = result->Kind == FilterDecisionKind::Blocked
            ? String::Format("BLOCKED by {0}: {1}", result->List, result->Rule)
            : result->Kind == FilterDecisionKind::Exception
                ? String::Format("EXCEPTION: {0} from {1}", result->Rule, result->List)
                : "CLEAN: no loaded network rule matches this URL.";
        SetWindowTextW(resultLabel, marshal_as<std::wstring>(message).c_str());
    }
    catch (Exception^ ex)
    {
        String^ message = String::Format("Invalid URL: {0}", ex->Message);
        SetWindowTextW(resultLabel, marshal_as<std::wstring>(message).c_str());
    }
}

static LRESULT CALLBACK WindowProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam)
{
    switch (message)
    {
    case WM_CREATE:
        CreateWindowW(L"STATIC", L"URL to check:", WS_CHILD | WS_VISIBLE, 16, 18, 90, 22, window, nullptr, nullptr, nullptr);
        inputBox = CreateWindowExW(WS_EX_CLIENTEDGE, L"EDIT", L"https://doubleclick.net/", WS_CHILD | WS_VISIBLE | ES_AUTOHSCROLL, 110, 15, 405, 26, window, (HMENU)100, nullptr, nullptr);
        CreateWindowW(L"BUTTON", L"Check", WS_CHILD | WS_VISIBLE | BS_DEFPUSHBUTTON, 525, 14, 80, 28, window, (HMENU)101, nullptr, nullptr);
        resultLabel = CreateWindowW(L"STATIC", L"Enter a URL and choose Check.", WS_CHILD | WS_VISIBLE, 16, 58, 590, 48, window, nullptr, nullptr, nullptr);
        return 0;
    case WM_COMMAND:
        if (LOWORD(wParam) == 101 || (LOWORD(wParam) == 100 && HIWORD(wParam) == EN_UPDATE)) CheckUrl();
        return 0;
    case WM_DESTROY: PostQuitMessage(0); return 0;
    }
    return DefWindowProcW(window, message, wParam, lParam);
}

int main(array<String^>^ args)
{
    if (args->Length > 0)
    {
        try
        {
            Uri^ uri = gcnew Uri(args[0]);
            FilterDecision^ result = AdBlockService::Shared->Check(uri, uri, ResourceKind::Other);
            Console::WriteLine(result->Kind == FilterDecisionKind::Blocked
                ? String::Format("BLOCKED | {0} | {1}", result->List, result->Rule)
                : result->Kind == FilterDecisionKind::Exception
                    ? String::Format("EXCEPTION | {0} | {1}", result->List, result->Rule)
                    : "CLEAN | no loaded network rule matches this URL");
            return 0;
        }
        catch (Exception^ ex) { Console::WriteLine("Invalid URL: " + ex->Message); return 2; }
    }
    HINSTANCE instance = GetModuleHandleW(nullptr);
    WNDCLASSW cls = {};
    cls.lpfnWndProc = WindowProc;
    cls.hInstance = instance;
    cls.hCursor = LoadCursor(nullptr, IDC_ARROW);
    cls.hbrBackground = (HBRUSH)(COLOR_WINDOW + 1);
    cls.lpszClassName = L"NativeBrowserFilterCheck";
    RegisterClassW(&cls);
    HWND window = CreateWindowW(cls.lpszClassName, L"NativeBrowser filter check", WS_OVERLAPPED | WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX, CW_USEDEFAULT, CW_USEDEFAULT, 635, 145, nullptr, nullptr, instance, nullptr);
    ShowWindow(window, SW_SHOW);
    UpdateWindow(window);
    MSG msg;
    while (GetMessageW(&msg, nullptr, 0, 0) > 0) { TranslateMessage(&msg); DispatchMessageW(&msg); }
    return (int)msg.wParam;
}
