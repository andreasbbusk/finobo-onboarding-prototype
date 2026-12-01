import {
  confirmCurrentEmail,
  confirmEmailChange,
  confirmPasswordReset,
  confirmPhoneChange,
  confirmSignUp,
  forgotPassword,
  getUser,
  signInWithPassword,
  signOut,
  signUp,
  updateEmail,
  updatePassword,
  updatePhone,
  verifyEmail,
} from './auth.functions'

export async function getUserAction() {
  return getUser()
}

export async function signInWithPasswordAction(rawData: unknown) {
  return signInWithPassword({ data: rawData })
}

export async function signUpAction(rawData: unknown) {
  return signUp({ data: rawData })
}

export async function confirmSignUpAction(rawData: unknown) {
  return confirmSignUp({ data: rawData })
}

export async function forgotPasswordAction(rawData: unknown) {
  return forgotPassword({ data: rawData })
}

export async function confirmPasswordResetAction(rawData: unknown) {
  return confirmPasswordReset({ data: rawData })
}

export async function signOutAction() {
  return signOut()
}

export async function updateEmailAction(rawData: unknown) {
  return updateEmail({ data: rawData })
}

export async function confirmCurrentEmailAction(rawData: unknown) {
  return confirmCurrentEmail({ data: rawData })
}

export async function confirmEmailChangeAction(rawData: unknown) {
  return confirmEmailChange({ data: rawData })
}

export async function updatePhoneAction(rawData: unknown) {
  return updatePhone({ data: rawData })
}

export async function confirmPhoneChangeAction(rawData: unknown) {
  return confirmPhoneChange({ data: rawData })
}

export async function verifyEmailAction() {
  return verifyEmail()
}

export async function updatePasswordAction(rawData: unknown) {
  return updatePassword({ data: rawData })
}
