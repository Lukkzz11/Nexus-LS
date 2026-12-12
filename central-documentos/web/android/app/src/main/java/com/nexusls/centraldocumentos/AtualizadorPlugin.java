package com.nexusls.centraldocumentos;

import android.content.Intent;
import android.net.Uri;
import android.os.Build;
import android.provider.Settings;
import androidx.core.content.FileProvider;
import com.getcapacitor.JSObject;
import com.getcapacitor.Plugin;
import com.getcapacitor.PluginCall;
import com.getcapacitor.PluginMethod;
import com.getcapacitor.annotation.CapacitorPlugin;
import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.security.MessageDigest;

/** Baixa o APK novo, confere o SHA-256 e abre o instalador do Android (o usuário só toca em "Instalar"). */
@CapacitorPlugin(name = "Atualizador")
public class AtualizadorPlugin extends Plugin {

    @PluginMethod
    public void baixarEInstalar(PluginCall call) {
        final String url = call.getString("url");
        final String sha = call.getString("sha256");
        if (url == null || !url.startsWith("https://") || sha == null || sha.length() != 64) {
            call.reject("DADOS_INVALIDOS", "Endereço ou hash da atualização inválido.");
            return;
        }
        // Sem a permissão "instalar apps desconhecidos" o Android não abre o instalador: leva o usuário à tela certa.
        if (Build.VERSION.SDK_INT >= 26 && !getContext().getPackageManager().canRequestPackageInstalls()) {
            Intent i = new Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, Uri.parse("package:" + getContext().getPackageName()));
            i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
            getContext().startActivity(i);
            call.reject("SEM_PERMISSAO", "Permita instalar atualizações para este app e toque em Atualizar de novo.");
            return;
        }
        new Thread(() -> {
            File dir = new File(getContext().getCacheDir(), "atualizacao");
            File apk = new File(dir, "app.apk");
            try {
                if (!dir.exists() && !dir.mkdirs()) throw new Exception("Sem espaço para guardar a atualização.");
                if (apk.exists()) apk.delete();
                HttpURLConnection c = (HttpURLConnection) new URL(url).openConnection();
                c.setConnectTimeout(15000);
                c.setReadTimeout(30000);
                if (c.getResponseCode() != 200) throw new Exception("O servidor respondeu " + c.getResponseCode() + ".");
                long total = c.getContentLengthLong();
                MessageDigest md = MessageDigest.getInstance("SHA-256");
                long lido = 0;
                int ultimo = -1;
                try (InputStream in = c.getInputStream(); FileOutputStream out = new FileOutputStream(apk)) {
                    byte[] buf = new byte[32768];
                    int n;
                    while ((n = in.read(buf)) > 0) {
                        out.write(buf, 0, n);
                        md.update(buf, 0, n);
                        lido += n;
                        int pct = total > 0 ? (int) (lido * 100 / total) : 0;
                        if (pct != ultimo) {
                            ultimo = pct;
                            JSObject p = new JSObject();
                            p.put("percentual", pct);
                            notifyListeners("progresso", p);
                        }
                    }
                }
                StringBuilder hex = new StringBuilder();
                for (byte b : md.digest()) hex.append(String.format("%02x", b));
                if (!hex.toString().equalsIgnoreCase(sha)) {
                    apk.delete();
                    throw new Exception("O arquivo baixado não confere com o esperado. Nada foi instalado.");
                }
                Uri uri = FileProvider.getUriForFile(getContext(), getContext().getPackageName() + ".fileprovider", apk);
                Intent i = new Intent(Intent.ACTION_VIEW);
                i.setDataAndType(uri, "application/vnd.android.package-archive");
                i.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION | Intent.FLAG_ACTIVITY_NEW_TASK);
                getContext().startActivity(i);
                call.resolve();
            } catch (Exception e) {
                call.reject("FALHOU", e.getMessage() == null ? "Falha ao baixar a atualização." : e.getMessage());
            }
        }).start();
    }
}
