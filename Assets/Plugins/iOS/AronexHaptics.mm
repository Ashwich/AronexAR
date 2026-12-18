// Short taps for firing and being hit (UIImpactFeedbackGenerator). style: 0 light, 1 medium, 2 heavy.
#import <UIKit/UIKit.h>

extern "C" void AronexHaptic(int style)
{
    UIImpactFeedbackStyle s = style <= 0 ? UIImpactFeedbackStyleLight : (style == 1 ? UIImpactFeedbackStyleMedium : UIImpactFeedbackStyleHeavy);
    UIImpactFeedbackGenerator *g = [[UIImpactFeedbackGenerator alloc] initWithStyle:s];
    [g impactOccurred];
}
