// Read the OS/browser color-scheme preference once, on first render, when the user hasn't picked
// a theme explicitly yet (see ThemeService). No MudBlazor-version-specific API involved.
window.getSystemDarkMode = () => window.matchMedia('(prefers-color-scheme: dark)').matches;

// Triggers a browser file-save for bytes fetched server-side (the CSV export needs a bearer
// token attached, which a plain <a href> link can't carry — see ShopSphereApiClient.DownloadOrdersCsvAsync
// and Admin/AllOrders.razor). Builds a Blob URL, clicks a throwaway <a download>, then revokes it.
window.downloadFileFromBytes = (fileName, base64Bytes, contentType) => {
    const bytes = Uint8Array.from(atob(base64Bytes), c => c.charCodeAt(0));
    const blob = new Blob([bytes], { type: contentType });
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = fileName;
    document.body.appendChild(link);
    link.click();
    document.body.removeChild(link);
    URL.revokeObjectURL(url);
};
