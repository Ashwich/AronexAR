package com.aronex.ar;

import android.app.Activity;
import android.os.CancellationSignal;
import android.util.Log;

import androidx.credentials.ClearCredentialStateRequest;
import androidx.credentials.Credential;
import androidx.credentials.CredentialManager;
import androidx.credentials.CredentialManagerCallback;
import androidx.credentials.CustomCredential;
import androidx.credentials.GetCredentialRequest;
import androidx.credentials.GetCredentialResponse;
import androidx.credentials.exceptions.ClearCredentialException;
import androidx.credentials.exceptions.GetCredentialCancellationException;
import androidx.credentials.exceptions.GetCredentialException;

import com.google.android.libraries.identity.googleid.GetSignInWithGoogleOption;
import com.google.android.libraries.identity.googleid.GoogleIdTokenCredential;

import java.util.concurrent.Executor;
import java.util.concurrent.Executors;

/** Sign in with Google through Android's Credential Manager. Results go back to Unity as "ok|id|name|email" or "err|reason". */
public class GoogleSignIn {
    public interface Callback { void onResult(String result); }

    private static final Executor EXEC = Executors.newSingleThreadExecutor();

    public static void signIn(final Activity activity, final String webClientId, final Callback cb) {
        activity.runOnUiThread(new Runnable() {
            @Override public void run() {
                try {
                    GetSignInWithGoogleOption option = new GetSignInWithGoogleOption.Builder(webClientId).build();
                    GetCredentialRequest request = new GetCredentialRequest.Builder().addCredentialOption(option).build();
                    CredentialManager.create(activity).getCredentialAsync(activity, request, new CancellationSignal(), EXEC,
                        new CredentialManagerCallback<GetCredentialResponse, GetCredentialException>() {
                            @Override public void onResult(GetCredentialResponse response) {
                                Credential c = response.getCredential();
                                if (c instanceof CustomCredential && GoogleIdTokenCredential.TYPE_GOOGLE_ID_TOKEN_CREDENTIAL.equals(c.getType())) {
                                    GoogleIdTokenCredential g = GoogleIdTokenCredential.createFrom(c.getData());
                                    cb.onResult("ok|" + clean(g.getId()) + "|" + clean(g.getDisplayName()) + "|" + clean(g.getId()));
                                } else {
                                    cb.onResult("err|unexpected credential " + c.getType());
                                }
                            }
                            @Override public void onError(GetCredentialException e) {
                                Log.w("AronexSignIn", "Google sign-in: " + e);
                                cb.onResult(e instanceof GetCredentialCancellationException ? "err|cancel" : "err|" + clean(e.getType() + " " + e.getMessage()));
                            }
                        });
                } catch (Throwable t) {
                    cb.onResult("err|" + clean(t.toString()));
                }
            }
        });
    }

    public static void signOut(final Activity activity) {
        try {
            CredentialManager.create(activity).clearCredentialStateAsync(new ClearCredentialStateRequest(), new CancellationSignal(), EXEC,
                new CredentialManagerCallback<Void, ClearCredentialException>() {
                    @Override public void onResult(Void v) { }
                    @Override public void onError(ClearCredentialException e) { Log.w("AronexSignIn", "sign out: " + e); }
                });
        } catch (Throwable t) {
            Log.w("AronexSignIn", "sign out: " + t);
        }
    }

    private static String clean(String s) { return s == null ? "" : s.replace('|', ' '); }
}
