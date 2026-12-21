// Sign in with Apple. Results go back to Unity as "ok|userId|name|email" or "err|reason" ("err|cancel" if the player closed it).
#import <Foundation/Foundation.h>
#import <AuthenticationServices/AuthenticationServices.h>
#import <UIKit/UIKit.h>

typedef void (*AronexAppleCb)(const char* result);
extern UIWindow* UnityGetMainWindow(void);

@interface AronexAppleSignIn : NSObject <ASAuthorizationControllerDelegate, ASAuthorizationControllerPresentationContextProviding>
@property (nonatomic, assign) AronexAppleCb cb;
@end

static AronexAppleSignIn* gAronexApple = nil;

static NSString* AronexClean(NSString* s) { return s == nil ? @"" : [s stringByReplacingOccurrencesOfString:@"|" withString:@" "]; }

@implementation AronexAppleSignIn

- (void)send:(NSString*)s
{
    AronexAppleCb cb = self.cb;
    dispatch_async(dispatch_get_main_queue(), ^{ if (cb) cb([s UTF8String]); });
}

- (void)authorizationController:(ASAuthorizationController*)controller didCompleteWithAuthorization:(ASAuthorization*)authorization
{
    if (![authorization.credential isKindOfClass:[ASAuthorizationAppleIDCredential class]]) { [self send:@"err|unexpected credential"]; return; }
    ASAuthorizationAppleIDCredential* c = (ASAuthorizationAppleIDCredential*)authorization.credential;
    NSString* name = @"";
    if (c.fullName != nil)
    {
        NSString* given = c.fullName.givenName ?: @"", *family = c.fullName.familyName ?: @"";
        name = [[NSString stringWithFormat:@"%@ %@", given, family] stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceCharacterSet]];
    }
    [self send:[NSString stringWithFormat:@"ok|%@|%@|%@", AronexClean(c.user), AronexClean(name), AronexClean(c.email)]];
}

- (void)authorizationController:(ASAuthorizationController*)controller didCompleteWithError:(NSError*)error
{
    if (error.code == ASAuthorizationErrorCanceled) [self send:@"err|cancel"];
    else [self send:[NSString stringWithFormat:@"err|%ld %@", (long)error.code, AronexClean(error.localizedDescription)]];
}

- (ASPresentationAnchor)presentationAnchorForAuthorizationController:(ASAuthorizationController*)controller
{
    return UnityGetMainWindow();
}

@end

extern "C" void AronexAppleSignIn_Start(AronexAppleCb cb)
{
    dispatch_async(dispatch_get_main_queue(), ^{
        if (gAronexApple == nil) gAronexApple = [[AronexAppleSignIn alloc] init];
        gAronexApple.cb = cb;
        ASAuthorizationAppleIDRequest* req = [[[ASAuthorizationAppleIDProvider alloc] init] createRequest];
        req.requestedScopes = @[ASAuthorizationScopeFullName, ASAuthorizationScopeEmail];
        ASAuthorizationController* ctl = [[ASAuthorizationController alloc] initWithAuthorizationRequests:@[req]];
        ctl.delegate = gAronexApple;
        ctl.presentationContextProvider = gAronexApple;
        [ctl performRequests];
    });
}
