#include "pch.h"
#include "CodeMdCommands.h"

HINSTANCE g_hInstance = nullptr;
std::atomic<ULONG> g_moduleRefCount{ 0 };

class CodeMdClassFactory final :
    public Microsoft::WRL::RuntimeClass<
        Microsoft::WRL::RuntimeClassFlags<Microsoft::WRL::ClassicCom>,
        IClassFactory>
{
public:
    IFACEMETHODIMP CreateInstance(IUnknown* pUnkOuter, REFIID riid, void** ppvObject) override
    {
        if (pUnkOuter) return CLASS_E_NOAGGREGATION;
        auto cmd = Microsoft::WRL::Make<CodeMdRootCommand>();
        return cmd.CopyTo(riid, ppvObject);
    }

    IFACEMETHODIMP LockServer(BOOL fLock) override
    {
        if (fLock) ++g_moduleRefCount;
        else --g_moduleRefCount;
        return S_OK;
    }
};

BOOL APIENTRY DllMain(HMODULE hModule, DWORD ul_reason_for_call, LPVOID)
{
    if (ul_reason_for_call == DLL_PROCESS_ATTACH)
    {
        g_hInstance = hModule;
        DisableThreadLibraryCalls(hModule);
    }
    return TRUE;
}

STDAPI DllGetClassObject(REFCLSID rclsid, REFIID riid, void** ppv)
{
    if (rclsid != CLSID_CodeMdRootCommand)
        return CLASS_E_CLASSNOTAVAILABLE;

    auto factory = Microsoft::WRL::Make<CodeMdClassFactory>();
    return factory.CopyTo(riid, ppv);
}

STDAPI DllCanUnloadNow()
{
    return (g_moduleRefCount.load() == 0) ? S_OK : S_FALSE;
}
